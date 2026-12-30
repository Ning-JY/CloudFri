using CloudFri.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CloudFri.Api.Services;

/// <summary>收费台账查询：项目应收/已收汇总与收款明细多维查看（只读聚合，控制器只做返回）。</summary>
public class FeeService
{
    private readonly AppDbContext _db;
    private readonly DataScopeService _scope;
    public FeeService(AppDbContext db, DataScopeService scope) { _db = db; _scope = scope; }

    /// <summary>收费台账：每项目的应收/已收/待收与最近收款（服务端分页；totals 按全部项目算）。</summary>
    public async Task<object> OverviewAsync(int page = 1, int pageSize = 15)
    {
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 100000);
        var scope = await _scope.CurrentAsync();
        var projQuery = _db.Projects.AsQueryable();
        if (!scope.All) projQuery = scope.NoDepartment ? projQuery.Where(x => false) : projQuery.Where(x => x.DepartmentId == null || scope.DeptIds.Contains(x.DepartmentId.Value));
        var all = await projQuery.OrderByDescending(x => x.AcceptedDate)
            .Select(p => new
            {
                p.Id, p.Code, p.Name, p.Client, p.Status, p.Fee,
                // 已开票/已收按分摊归集（一张票可分摊多项目）
                Received = (from a in _db.ReceiptAllocations join r in _db.Receipts on a.ReceiptId equals r.Id
                            where a.ProjectId == p.Id && r.IsReceived select (decimal?)a.Amount).Sum() ?? 0,
                Invoiced = (from a in _db.ReceiptAllocations join r in _db.Receipts on a.ReceiptId equals r.Id
                            where a.ProjectId == p.Id select (decimal?)a.Amount).Sum() ?? 0,
                LastReceiptDate = (from a in _db.ReceiptAllocations join r in _db.Receipts on a.ReceiptId equals r.Id
                                   where a.ProjectId == p.Id select (DateOnly?)r.Date).Max(),
                ReceiptCount = _db.ReceiptAllocations.Count(a => a.ProjectId == p.Id),
                ContractNo = (from pc in _db.ProjectContracts join c in _db.Contracts on pc.ContractId equals c.Id
                              where pc.ProjectId == p.Id orderby pc.IsPrimary descending select c.No).FirstOrDefault(),
                ContractName = (from pc in _db.ProjectContracts join c in _db.Contracts on pc.ContractId equals c.Id
                                where pc.ProjectId == p.Id orderby pc.IsPrimary descending select c.Name).FirstOrDefault()
            }).ToListAsync();
        var totals = new
        {
            FeeTotal = all.Sum(x => x.Fee),
            ReceivedTotal = all.Sum(x => x.Received),
            InvoicedTotal = all.Sum(x => x.Invoiced),
            ProjectCount = all.Count
        };
        var rows = all.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return new { rows, totals, total = all.Count };
    }

    /// <summary>收费台账按合同维度：每合同一行，展开看关联项目分摊（应收=项目咨询费，
    /// 已开票/已收按分摊且票据指定了本合同归集）；未关联合同的项目归入一行。</summary>
    public async Task<object> ByContractAsync()
    {
        var scope = await _scope.CurrentAsync();
        var contractQuery = _db.Contracts.AsQueryable();
        var projectQuery = _db.Projects.AsQueryable();
        if (!scope.All)
        {
            contractQuery = scope.NoDepartment ? contractQuery.Where(x => false) : contractQuery.Where(x => x.DepartmentId == null || scope.DeptIds.Contains(x.DepartmentId.Value));
            projectQuery = scope.NoDepartment ? projectQuery.Where(x => false) : projectQuery.Where(x => x.DepartmentId == null || scope.DeptIds.Contains(x.DepartmentId.Value));
        }
        var contracts = await contractQuery.OrderByDescending(c => c.SignDate).ThenByDescending(c => c.Id)
            .Select(c => new { c.Id, c.No, c.Name, c.PartyA, c.Amount }).ToListAsync();
        var links = await _db.ProjectContracts.ToListAsync();
        var projects = await projectQuery.Select(p => new { p.Id, p.Code, p.Name, p.Client, p.Status, p.Fee }).ToListAsync();
        var allocs = await (from a in _db.ReceiptAllocations
                            join r in _db.Receipts on a.ReceiptId equals r.Id
                            select new { a.ProjectId, Amount = a.Amount ?? 0, r.ContractId, r.IsReceived }).ToListAsync();
        object ProjRow(dynamic p, int? contractId) => new
        {
            p.Id, p.Code, p.Name, p.Client, p.Status, p.Fee,
            Invoiced = allocs.Where(a => a.ProjectId == p.Id && a.ContractId == contractId).Sum(a => a.Amount),
            Received = allocs.Where(a => a.ProjectId == p.Id && a.ContractId == contractId && a.IsReceived).Sum(a => a.Amount)
        };
        var rows = new List<object>();
        var linkedProjectIds = new HashSet<int>();
        foreach (var c in contracts)
        {
            var pids = links.Where(l => l.ContractId == c.Id).Select(l => l.ProjectId).ToList();
            pids.ForEach(id => linkedProjectIds.Add(id));
            var ps = projects.Where(p => pids.Contains(p.Id)).Select(p => ProjRow(p, c.Id)).ToList();
            // 合同已开票/已收按整票计（含未分摊的票），项目行只计分摊部分，差额即未分摊
            var cInvoiced = await _db.Receipts.Where(r => r.ContractId == c.Id).SumAsync(r => (decimal?)r.Amount) ?? 0;
            var cReceived = await _db.Receipts.Where(r => r.ContractId == c.Id && r.IsReceived).SumAsync(r => (decimal?)r.Amount) ?? 0;
            rows.Add(new
            {
                c.Id, c.No, c.Name, c.PartyA, c.Amount,
                ProjectCount = ps.Count,
                Fee = ps.Sum(x => (decimal)((dynamic)x).Fee),
                Invoiced = cInvoiced,
                Received = cReceived,
                UnallocatedInvoiced = cInvoiced - ps.Sum(x => (decimal)((dynamic)x).Invoiced),
                UnallocatedReceived = cReceived - ps.Sum(x => (decimal)((dynamic)x).Received),
                Projects = ps
            });
        }
        var unlinked = projects.Where(p => !linkedProjectIds.Contains(p.Id)).Select(p => ProjRow(p, null)).ToList();
        if (unlinked.Count > 0)
            rows.Add(new
            {
                Id = (int?)null, No = (string?)null, Name = "未关联合同", PartyA = (string?)null, Amount = (decimal?)null,
                ProjectCount = unlinked.Count,
                Fee = unlinked.Sum(x => (decimal)((dynamic)x).Fee),
                Invoiced = unlinked.Sum(x => (decimal)((dynamic)x).Invoiced),
                Received = unlinked.Sum(x => (decimal)((dynamic)x).Received),
                Projects = unlinked
            });
        return new { rows };
    }

    /// <summary>收款明细多维查看：可按项目、按合同筛选，或按项目名/合同号搜索。</summary>
    public async Task<object> ReceiptsAsync(int? projectId = null, int? contractId = null, string? q = null, int page = 1, int pageSize = 15)
    {
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 100000);
        var query = from r in _db.Receipts
                    join p in _db.Projects on r.ProjectId equals p.Id
                    join c in _db.Contracts on r.ContractId equals c.Id into gj
                    from c in gj.DefaultIfEmpty()
                    select new { r, p, c };
        if (projectId != null) query = query.Where(x => _db.ReceiptAllocations.Any(a => a.ReceiptId == x.r.Id && a.ProjectId == projectId.Value));
        if (contractId != null) query = query.Where(x => x.r.ContractId == contractId.Value);
        if (!string.IsNullOrWhiteSpace(q))
            query = query.Where(x => x.p.Name.Contains(q) || x.p.Code.Contains(q)
                || (x.c != null && (x.c.No.Contains(q) || x.c.Name.Contains(q))));
        var scope = await _scope.CurrentAsync();
        var rawRows = await query.OrderByDescending(x => x.r.Date).ThenByDescending(x => x.r.Id)
            .Select(x => new
            {
                ProjectDeptId = x.p.DepartmentId,
                ContractDeptId = x.c != null ? x.c.DepartmentId : null,
                x.r.Id, x.r.Date, x.r.Amount, x.r.Method, x.r.Handler, x.r.Note, x.r.InvoiceNo, x.r.Issuer, x.r.InvoiceFileName, x.r.IsReceived, x.r.ReceivedDate,
                x.r.ProjectId, ProjectCode = x.p.Code, ProjectName = x.p.Name,
                x.r.ContractId,
                ContractNo = x.c != null ? x.c.No : null,
                ContractName = x.c != null ? x.c.Name : null
            }).ToListAsync();
        // 收费跟随合同/项目归属：合同或主项目任一在可见范围内即显示（分摊项目在项目详情里另行跟随项目）
        var allRows = rawRows.Where(x => scope.CanSee(x.ContractDeptId) && x.ContractDeptId != null
            || scope.CanSee(x.ProjectDeptId)).ToList();
        // 合计（total/receivedTotal/count）按筛选后全量算，rows 只回当前页
        var pageRows = allRows.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        var pageIds = pageRows.Select(x => x.Id).ToList();
        var allocMap = (await (from a in _db.ReceiptAllocations
                               join p in _db.Projects on a.ProjectId equals p.Id
                               where pageIds.Contains(a.ReceiptId)
                               select new { a.ReceiptId, a.ProjectId, ProjectCode = p.Code, ProjectName = p.Name, a.Amount })
                        .ToListAsync()).GroupBy(a => a.ReceiptId).ToDictionary(g => g.Key, g => g.ToList());
        var rows = pageRows.Select(x => new
        {
            x.Id, x.Date, x.Amount, x.Method, x.Handler, x.Note, x.InvoiceNo, x.Issuer, x.InvoiceFileName, x.IsReceived, x.ReceivedDate,
            x.ProjectId, x.ProjectCode, x.ProjectName, x.ContractId, x.ContractNo, x.ContractName,
            Allocations = allocMap.TryGetValue(x.Id, out var al) ? al : null
        }).ToList();
        return new { rows, total = allRows.Sum(x => x.Amount), receivedTotal = allRows.Where(x => x.IsReceived).Sum(x => x.Amount), count = allRows.Count };
    }
}
