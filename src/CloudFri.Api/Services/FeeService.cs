using CloudFri.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CloudFri.Api.Services;

/// <summary>收费台账查询：项目应收/已收汇总与收款明细多维查看（只读聚合，控制器只做返回）。</summary>
public class FeeService
{
    private readonly AppDbContext _db;
    public FeeService(AppDbContext db) => _db = db;

    /// <summary>收费台账：每项目的应收/已收/待收与最近收款。</summary>
    public async Task<object> OverviewAsync()
    {
        var rows = await _db.Projects.OrderByDescending(x => x.AcceptedDate)
            .Select(p => new
            {
                p.Id, p.Code, p.Name, p.Client, p.Status, p.Fee,
                Received = _db.Receipts.Where(r => r.ProjectId == p.Id && r.IsReceived).Sum(r => (decimal?)r.Amount) ?? 0,
                Invoiced = _db.Receipts.Where(r => r.ProjectId == p.Id).Sum(r => (decimal?)r.Amount) ?? 0,
                LastReceiptDate = _db.Receipts.Where(r => r.ProjectId == p.Id).Max(r => (DateOnly?)r.Date),
                ReceiptCount = _db.Receipts.Count(r => r.ProjectId == p.Id)
            }).ToListAsync();
        var totals = new
        {
            FeeTotal = rows.Sum(x => x.Fee),
            ReceivedTotal = rows.Sum(x => x.Received),
            ProjectCount = rows.Count
        };
        return new { rows, totals };
    }

    /// <summary>收款明细多维查看：可按项目、按合同筛选，或按项目名/合同号搜索。</summary>
    public async Task<object> ReceiptsAsync(int? projectId = null, int? contractId = null, string? q = null)
    {
        var query = from r in _db.Receipts
                    join p in _db.Projects on r.ProjectId equals p.Id
                    join c in _db.Contracts on r.ContractId equals c.Id into gj
                    from c in gj.DefaultIfEmpty()
                    select new { r, p, c };
        if (projectId != null) query = query.Where(x => x.r.ProjectId == projectId.Value);
        if (contractId != null) query = query.Where(x => x.r.ContractId == contractId.Value);
        if (!string.IsNullOrWhiteSpace(q))
            query = query.Where(x => x.p.Name.Contains(q) || x.p.Code.Contains(q)
                || (x.c != null && (x.c.No.Contains(q) || x.c.Name.Contains(q))));
        var rows = await query.OrderByDescending(x => x.r.Date).ThenByDescending(x => x.r.Id)
            .Select(x => new
            {
                x.r.Id, x.r.Date, x.r.Amount, x.r.Method, x.r.Handler, x.r.Note, x.r.InvoiceNo, x.r.IsReceived, x.r.ReceivedDate,
                x.r.ProjectId, ProjectCode = x.p.Code, ProjectName = x.p.Name,
                x.r.ContractId,
                ContractNo = x.c != null ? x.c.No : null,
                ContractName = x.c != null ? x.c.Name : null
            }).ToListAsync();
        return new { rows, total = rows.Sum(x => x.Amount), receivedTotal = rows.Where(x => x.IsReceived).Sum(x => x.Amount), count = rows.Count };
    }
}
