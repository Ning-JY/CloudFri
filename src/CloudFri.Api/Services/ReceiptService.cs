using CloudFri.Api.Data;
using CloudFri.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace CloudFri.Api.Services;

/// <summary>开票/收款业务（两段式：登记开票 → 确认收款）。所属合同必须存在且已关联到本项目，杜绝跨项目挂账。</summary>
public class ReceiptService
{
    private readonly AppDbContext _db;
    private readonly FileStorage _storage;
    private readonly DataScopeService _scope;
    public ReceiptService(AppDbContext db, FileStorage storage, DataScopeService scope) { _db = db; _storage = storage; _scope = scope; }

    /// <summary>收费跟随项目/合同归属：项目在数据范围内才可操作其开票记录。</summary>
    private async Task<bool> ProjectVisibleAsync(int projectId)
    {
        var proj = await _db.Projects.FindAsync(projectId);
        return proj != null && (await _scope.CurrentAsync()).CanSee(proj.DepartmentId);
    }

    public record AllocReq(int ProjectId, decimal? Amount);
    public record ReceiptReq(DateOnly Date, decimal Amount, string? Method, string? Handler, string? Note, int? ContractId = null, string? InvoiceNo = null, List<AllocReq>? Allocations = null, string? Issuer = null);
    public record ReceiptEditReq(DateOnly Date, decimal Amount, string? Method, string? Handler, string? Note, int? ContractId = null, string? InvoiceNo = null, bool IsReceived = false, DateOnly? ReceivedDate = null, List<AllocReq>? Allocations = null, string? Issuer = null);

    /// <summary>校验分摊：不传则默认整票归主项目；传了须每项金额&gt;0、项目不重复、合计等于整票金额，
    /// 且指定合同时每个分摊项目都须已关联该合同。返回 (分摊列表, 错误)。</summary>
    private async Task<(List<AllocReq> Allocs, string? Error)> ValidateAllocationsAsync(int mainProjectId, decimal total, int? contractId, List<AllocReq>? allocs)
    {
        if (allocs == null)
            return (new List<AllocReq> { new(mainProjectId, total) }, null);
        if (allocs.Count == 0)
            return (allocs, null);  // 都不填：整票只挂合同、不分到项目
        if (allocs.Any(a => a.Amount <= 0)) return (allocs, "分摊金额必须大于 0");
        if (allocs.Select(a => a.ProjectId).Distinct().Count() != allocs.Count) return (allocs, "分摊项目不能重复");
        // 要么都不填（关联项目但未分摊），要么都填且合计等于整票金额
        var filled = allocs.Count(a => a.Amount != null);
        if (filled > 0 && filled < allocs.Count) return (allocs, "分摊要么都不填，要么每个项目都填");
        if (filled == allocs.Count && Math.Abs(allocs.Sum(a => a.Amount!.Value) - total) > 0.01m)
            return (allocs, $"分摊合计 {allocs.Sum(a => a.Amount!.Value):0.00} 元与整票金额 {total:0.00} 元不一致");
        foreach (var a in allocs)
        {
            if (!await ProjectVisibleAsync(a.ProjectId)) return (allocs, "分摊项目不存在");
            var err = await ValidateContractAsync(a.ProjectId, contractId);
            if (err != null) return (allocs, err);
        }
        return (allocs, null);
    }

    private async Task ReplaceAllocationsAsync(int receiptId, List<AllocReq> allocs)
    {
        _db.ReceiptAllocations.RemoveRange(_db.ReceiptAllocations.Where(x => x.ReceiptId == receiptId));
        foreach (var a in allocs)
            _db.ReceiptAllocations.Add(new ReceiptAllocation { ReceiptId = receiptId, ProjectId = a.ProjectId, Amount = a.Amount });
        await _db.SaveChangesAsync();
    }
    public record ConfirmReq(DateOnly? ReceivedDate);

    /// <summary>校验所属合同：合同必须存在，且必须已关联到该项目（修复：原先只验存在，收款可挂到别的项目的合同）。</summary>
    private async Task<string?> ValidateContractAsync(int projectId, int? contractId)
    {
        if (contractId is not int cid) return null;
        var contract = await _db.Contracts.FindAsync(cid);
        if (contract == null || !(await _scope.CurrentAsync()).CanSee(contract.DepartmentId))
            return "所选合同不存在";
        if (!await _db.ProjectContracts.AnyAsync(x => x.ProjectId == projectId && x.ContractId == cid))
            return "所选合同未关联到该项目";
        return null;
    }

    /// <summary>新增开票：项目不存在返回 (null, null, true)。</summary>
    public async Task<(Receipt? Rec, string? Error, bool ProjectMissing)> CreateAsync(int projectId, ReceiptReq req)
    {
        if (!await ProjectVisibleAsync(projectId)) return (null, null, true);
        if (req.ContractId == null) return (null, "请选择所属合同（不选合同不能开票）", false);
        var error = await ValidateContractAsync(projectId, req.ContractId);
        if (error != null) return (null, error, false);
        var (allocs, allocErr) = await ValidateAllocationsAsync(projectId, req.Amount, req.ContractId, req.Allocations);
        if (allocErr != null) return (null, allocErr, false);
        var r = new Receipt { ProjectId = allocs.Count > 0 ? allocs[0].ProjectId : projectId, Issuer = req.Issuer, ContractId = req.ContractId, Date = req.Date, Amount = req.Amount, Method = req.Method, Handler = req.Handler, Note = req.Note, InvoiceNo = req.InvoiceNo, IsReceived = false };
        _db.Receipts.Add(r);
        await _db.SaveChangesAsync();
        await ReplaceAllocationsAsync(r.Id, allocs);
        return (r, null, false);
    }

    /// <summary>编辑开票记录：记录不存在返回 (null, null)；合同校验失败返回错误信息。</summary>
    public async Task<(Receipt? Rec, string? Error)> UpdateAsync(int projectId, int id, ReceiptEditReq req)
    {
        if (!await ProjectVisibleAsync(projectId)) return (null, null);
        var r = await _db.Receipts.FirstOrDefaultAsync(x => x.Id == id);
        if (r == null) return (null, null);
        if (req.ContractId == null) return (null, "请选择所属合同（不选合同不能开票）");
        var error = await ValidateContractAsync(projectId, req.ContractId);
        if (error != null) return (null, error);
        var (allocs, allocErr) = await ValidateAllocationsAsync(projectId, req.Amount, req.ContractId, req.Allocations);
        if (allocErr != null) return (null, allocErr);
        r.Date = req.Date;
        r.Amount = req.Amount;
        r.Method = req.Method;
        r.Handler = req.Handler;
        r.Note = req.Note;
        r.ContractId = req.ContractId;
        r.InvoiceNo = req.InvoiceNo;
        r.IsReceived = req.IsReceived;
        r.ReceivedDate = req.IsReceived
            ? (req.ReceivedDate ?? r.ReceivedDate ?? DateOnly.FromDateTime(DateTime.Now))
            : null;
        r.ProjectId = allocs.Count > 0 ? allocs[0].ProjectId : projectId;
        r.Issuer = req.Issuer;
        await _db.SaveChangesAsync();
        await ReplaceAllocationsAsync(r.Id, allocs);
        return (r, null);
    }

    /// <summary>确认收款：不存在返回 null。</summary>
    public async Task<Receipt?> ConfirmAsync(int projectId, int id, ConfirmReq req)
    {
        if (!await ProjectVisibleAsync(projectId)) return null;
        var r = await _db.Receipts.FirstOrDefaultAsync(x => x.Id == id);
        if (r == null) return null;
        r.IsReceived = true;
        r.ReceivedDate = req.ReceivedDate ?? DateOnly.FromDateTime(DateTime.Now);
        await _db.SaveChangesAsync();
        return r;
    }

    /// <summary>删除开票记录（连带发票物理文件）：不存在返回 null。</summary>
    public async Task<Receipt?> DeleteAsync(int projectId, int id)
    {
        if (!await ProjectVisibleAsync(projectId)) return null;
        var r = await _db.Receipts.FirstOrDefaultAsync(x => x.Id == id);
        if (r == null) return null;
        var invoicePath = r.InvoiceStoredPath;
        _db.ReceiptAllocations.RemoveRange(_db.ReceiptAllocations.Where(x => x.ReceiptId == id));
        _db.Receipts.Remove(r);
        await _db.SaveChangesAsync();
        if (invoicePath != null) FileStorage.TryDeletePhysical(invoicePath);
        return r;
    }

    // ---------- 发票文件（挂在开票记录上，一条记录一份，重传替换） ----------

    /// <summary>上传/替换发票文件：记录不存在返回 null。</summary>
    public async Task<Receipt?> SaveInvoiceAsync(int projectId, int id, string fileName, Stream content, long size)
    {
        if (!await ProjectVisibleAsync(projectId)) return null;
        var r = await _db.Receipts.FirstOrDefaultAsync(x => x.Id == id);
        if (r == null) return null;
        var oldPath = r.InvoiceStoredPath;
        var stored = await _storage.SaveAsync(content, fileName, "projects", projectId.ToString(), "invoices");
        r.InvoiceFileName = fileName;
        r.InvoiceStoredPath = stored;
        r.InvoiceSizeBytes = size;
        await _db.SaveChangesAsync();
        if (oldPath != null && oldPath != stored) FileStorage.TryDeletePhysical(oldPath);
        return r;
    }

    /// <summary>取记录的发票信息（供下载）：无记录或未上传发票返回 null。</summary>
    public async Task<Receipt?> GetInvoiceAsync(int projectId, int id)
    {
        if (!await ProjectVisibleAsync(projectId)) return null;
        var r = await _db.Receipts.FirstOrDefaultAsync(x => x.Id == id);
        return r?.InvoiceStoredPath != null ? r : null;
    }

    /// <summary>删除发票文件（记录保留、清空发票字段）：不存在返回 null。</summary>
    public async Task<Receipt?> DeleteInvoiceAsync(int projectId, int id)
    {
        if (!await ProjectVisibleAsync(projectId)) return null;
        var r = await _db.Receipts.FirstOrDefaultAsync(x => x.Id == id);
        if (r == null) return null;
        var oldPath = r.InvoiceStoredPath;
        r.InvoiceFileName = null;
        r.InvoiceStoredPath = null;
        r.InvoiceSizeBytes = null;
        await _db.SaveChangesAsync();
        if (oldPath != null) FileStorage.TryDeletePhysical(oldPath);
        return r;
    }
}
