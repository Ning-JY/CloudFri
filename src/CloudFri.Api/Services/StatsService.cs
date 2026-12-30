using CloudFri.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CloudFri.Api.Services;

/// <summary>工作台与统计页聚合（控制器只做返回）。</summary>
public class StatsService
{
    private readonly AppDbContext _db;
    private readonly DataScopeService _scope;
    public StatsService(AppDbContext db, DataScopeService scope) { _db = db; _scope = scope; }

    public async Task<object> DashboardAsync()
    {
        var scope = await _scope.CurrentAsync();
        var projQuery = _db.Projects.AsQueryable();
        if (!scope.All) projQuery = scope.NoDepartment ? projQuery.Where(x => false) : projQuery.Where(x => x.DepartmentId == null || scope.DeptIds.Contains(x.DepartmentId.Value));
        var projects = await projQuery
            .Select(p => new { p.Id, p.Code, p.Name, p.Client, p.BizType, p.Status, p.Fee, p.SubmitAmount, p.ApprovedAmount, p.AcceptedDate, p.OwnerMemberId })
            .ToListAsync();
        var visibleProjectIds = projects.Select(p => p.Id).ToHashSet();
        var receipts = (await _db.Receipts.Select(r => new { r.ProjectId, r.Amount, r.Date, r.IsReceived, r.ReceivedDate }).ToListAsync())
            .Where(r => visibleProjectIds.Contains(r.ProjectId)).ToList();
        var members = await _db.Members.Where(m => m.IsActive).Select(m => new { m.Id, m.Name }).ToListAsync();

        // 「已收」口径（v1.1 两段式）：只计已确认收款的记录；月度趋势按到账日期计
        var receivedByProject = receipts.Where(r => r.IsReceived).GroupBy(r => r.ProjectId).ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));
        var feeTotal = projects.Sum(p => p.Fee);
        var receivedTotal = receipts.Where(r => r.IsReceived).Sum(r => r.Amount);
        var invoicedTotal = receipts.Sum(r => r.Amount);

        var byStatus = projects.GroupBy(p => p.Status).Select(g => new { Status = g.Key, Count = g.Count() }).ToList();
        var byType = projects.GroupBy(p => p.BizType).Select(g => new { Type = g.Key, Count = g.Count(), Fee = g.Sum(x => x.Fee) }).ToList();

        var now = DateTime.Now;
        var monthly = Enumerable.Range(0, 6).Select(i =>
        {
            var d = new DateTime(now.Year, now.Month, 1).AddMonths(-(5 - i));
            return new
            {
                Month = d.ToString("yyyy-MM"),
                NewProjects = projects.Count(p => p.AcceptedDate != null && p.AcceptedDate.Value.Year == d.Year && p.AcceptedDate.Value.Month == d.Month),
                Received = receipts.Where(r => r.IsReceived && (r.ReceivedDate ?? r.Date).Year == d.Year && (r.ReceivedDate ?? r.Date).Month == d.Month).Sum(r => r.Amount)
            };
        }).ToList();

        var byMember = members.Select(m => new
        {
            m.Id, m.Name,
            ProjectCount = projects.Count(p => p.OwnerMemberId == m.Id),
            Fee = projects.Where(p => p.OwnerMemberId == m.Id).Sum(p => p.Fee)
        }).OrderByDescending(x => x.ProjectCount).ToList();

        var recent = projects.OrderByDescending(p => p.AcceptedDate).Take(8)
            .Select(p => new { p.Id, p.Code, p.Name, p.BizType, p.Status, p.AcceptedDate }).ToList();

        var pending = projects.Where(p => p.Status is "编制中" or "审核中")
            .OrderBy(p => p.AcceptedDate).Take(8)
            .Select(p => new { p.Id, p.Code, p.Name, p.Status, p.AcceptedDate }).ToList();

        return new
        {
            Kpi = new
            {
                ProjectTotal = projects.Count,
                InProgress = projects.Count(p => p.Status is "编制中" or "审核中"),
                Reported = projects.Count(p => p.Status == "已出报告"),
                FeeTotal = feeTotal,
                ReceivedTotal = receivedTotal,
                InvoicedTotal = invoicedTotal,
                Unreceived = feeTotal - receivedTotal
            },
            ByStatus = byStatus,
            ByType = byType,
            Monthly = monthly,
            ByMember = byMember,
            Recent = recent,
            Pending = pending,
            ReceivedByProject = receivedByProject
        };
    }
}
