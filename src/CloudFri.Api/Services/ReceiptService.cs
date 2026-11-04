using CloudFri.Api.Data;
using CloudFri.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace CloudFri.Api.Services;

/// <summary>开票/收款业务（两段式：登记开票 → 确认收款）。所属合同必须存在且已关联到本项目，杜绝跨项目挂账。</summary>
public class ReceiptService
{
    private readonly AppDbContext _db;
    private readonly FileStorage _storage;
    public ReceiptService(AppDbContext db, FileStorage storage) { _db = db; _storage = storage; }

    public record ReceiptReq(DateOnly Date, decimal Amount, string? Method, string? Handler, string? Note, int? ContractId = null, string? InvoiceNo = null);
    public record ReceiptEditReq(DateOnly Date, decimal Amount, string? Method, string? Handler, string? Note, int? ContractId = null, string? InvoiceNo = null, bool IsReceived = false, DateOnly? ReceivedDate = null);
    public record ConfirmReq(DateOnly? ReceivedDate);

    /// <summary>校验所属合同：合同必须存在，且必须已关联到该项目（修复：原先只验存在，收款可挂到别的项目的合同）。</summary>
    private async Task<string?> ValidateContractAsync(int projectId, int? contractId)
    {
        if (contractId is not int cid) return null;
        if (!await _db.Contracts.AnyAsync(x => x.Id == cid))
            return "所选合同不存在";
        if (!await _db.ProjectContracts.AnyAsync(x => x.ProjectId == projectId && x.ContractId == cid))
            return "所选合同未关联到该项目";
        return null;
    }

    /// <summary>新增开票：项目不存在返回 (null, null, true)。</summary>
    public async Task<(Receipt? Rec, string? Error, bool ProjectMissing)> CreateAsync(int projectId, ReceiptReq req)
    {
        if (!await _db.Projects.AnyAsync(x => x.Id == projectId)) return (null, null, true);
        var error = await ValidateContractAsync(projectId, req.ContractId);
        if (error != null) return (null, error, false);
        var r = new Receipt { ProjectId = projectId, ContractId = req.ContractId, Date = req.Date, Amount = req.Amount, Method = req.Method, Handler = req.Handler, Note = req.Note, InvoiceNo = req.InvoiceNo, IsReceived = false };
        _db.Receipts.Add(r);
        await _db.SaveChangesAsync();
        return (r, null, false);
    }

    /// <summary>编辑开票记录：记录不存在返回 (null, null)；合同校验失败返回错误信息。</summary>
    public async Task<(Receipt? Rec, string? Error)> UpdateAsync(int projectId, int id, ReceiptEditReq req)
    {
        var r = await _db.Receipts.FirstOrDefaultAsync(x => x.Id == id && x.ProjectId == projectId);
        if (r == null) return (null, null);
        var error = await ValidateContractAsync(projectId, req.ContractId);
        if (error != null) return (null, error);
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
        await _db.SaveChangesAsync();
        return (r, null);
    }

    /// <summary>确认收款：不存在返回 null。</summary>
    public async Task<Receipt?> ConfirmAsync(int projectId, int id, ConfirmReq req)
    {
        var r = await _db.Receipts.FirstOrDefaultAsync(x => x.Id == id && x.ProjectId == projectId);
        if (r == null) return null;
        r.IsReceived = true;
        r.ReceivedDate = req.ReceivedDate ?? DateOnly.FromDateTime(DateTime.Now);
        await _db.SaveChangesAsync();
        return r;
    }

    /// <summary>删除开票记录（连带发票物理文件）：不存在返回 null。</summary>
    public async Task<Receipt?> DeleteAsync(int projectId, int id)
    {
        var r = await _db.Receipts.FirstOrDefaultAsync(x => x.Id == id && x.ProjectId == projectId);
        if (r == null) return null;
        var invoicePath = r.InvoiceStoredPath;
        _db.Receipts.Remove(r);
        await _db.SaveChangesAsync();
        if (invoicePath != null) FileStorage.TryDeletePhysical(invoicePath);
        return r;
    }

    // ---------- 发票文件（挂在开票记录上，一条记录一份，重传替换） ----------

    /// <summary>上传/替换发票文件：记录不存在返回 null。</summary>
    public async Task<Receipt?> SaveInvoiceAsync(int projectId, int id, string fileName, Stream content, long size)
    {
        var r = await _db.Receipts.FirstOrDefaultAsync(x => x.Id == id && x.ProjectId == projectId);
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
        var r = await _db.Receipts.FirstOrDefaultAsync(x => x.Id == id && x.ProjectId == projectId);
        return r?.InvoiceStoredPath != null ? r : null;
    }

    /// <summary>删除发票文件（记录保留、清空发票字段）：不存在返回 null。</summary>
    public async Task<Receipt?> DeleteInvoiceAsync(int projectId, int id)
    {
        var r = await _db.Receipts.FirstOrDefaultAsync(x => x.Id == id && x.ProjectId == projectId);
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
