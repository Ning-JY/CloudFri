using CloudFri.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CloudFri.Api.Services;

/// <summary>
/// 数据权限（部门隔离）：按角色 DataScope + 成员所属部门算出当前用户可见的归属部门集合。
/// 业务数据（项目/合同/投标/资料库）带 DepartmentId 归属部门；收费跟随合同/项目归属；统计按可见项目算。
///
/// 可见规则：
/// - 超级管理员、任一角色 DataScope=1（全部）→ 全部数据；
/// - 账号未关联成员、或成员未挂任何部门 → 看不到任何业务数据（用户拍板：没挂部门默认不可见，含归属为空的数据）；
/// - 否则取成员所属全部部门（主部门 + 兼职部门），按多角色中最大的 DataScope 展开：
///   DataScope=2（本部门及下级）：所属部门 + 其下级部门；所属为二级部门时再加其一级部门（看一级直属数据）；
///   DataScope=3（本部门）：所属部门；所属为二级部门时再加其一级部门（看一级直属数据）。
///   即一级部门成员在 DataScope=2 时看本一级及下属二级全部，二级部门成员看本二级 + 一级直属。
/// - 归属部门为空（DepartmentId=null）的数据对已挂部门账号可见（存量回填不了的、公共资料、扫描收件箱），无部门账号不可见。
/// 越权访问详情/编辑/删除统一返回 404（不泄露数据存在性）。
/// </summary>
public class DataScopeService
{
    private readonly AppDbContext _db;
    private readonly IHttpContextAccessor? _http;
    private Scope? _current;
    public DataScopeService(AppDbContext db, IHttpContextAccessor? http = null) { _db = db; _http = http; }

    /// <summary>当前请求登录用户 Id（无 HttpContext 时为 0，如种子回填）。</summary>
    public int CurrentUserId => _http?.HttpContext?.User.UserId() ?? 0;

    /// <summary>当前请求用户的数据范围（Scoped 内缓存，同一请求只算一次）。</summary>
    public async Task<Scope> CurrentAsync() => _current ??= await ResolveAsync(CurrentUserId);

    /// <summary>可见范围：All=true 看全部；NoDepartment=true（未关联成员/未挂部门且无全部范围角色）什么业务数据都看不到；
    /// 否则 DeptIds 为可见归属部门集合（空归属数据对已挂部门账号可见）。</summary>
    public record Scope(bool All, int[] DeptIds, bool NoDepartment = false)
    {
        public bool CanSee(int? departmentId)
            => !NoDepartment && (All || departmentId == null || DeptIds.Contains(departmentId.Value));
    }

    public static readonly Scope AllScope = new(true, Array.Empty<int>());
    /// <summary>无部门账号范围：业务数据全不可见（含空归属）。</summary>
    public static readonly Scope NoDepartmentScope = new(false, Array.Empty<int>(), true);

    public async Task<Scope> ResolveAsync(int userId)
    {
        var user = await _db.Users.FindAsync(userId);
        if (user == null || !user.IsActive) return NoDepartmentScope;
        var roles = await _db.UserRoles.Where(x => x.UserId == userId)
            .Join(_db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r).ToListAsync();
        if (user.Role == "Admin" || roles.Any(r => r.IsSystem)) return AllScope;
        // 多角色取最大范围：数值越小范围越大（1 全部 > 2 本部门及下级 > 3 本部门）；未设置按本部门
        var dataScope = roles.Count == 0 ? 3 : roles.Min(r => r.DataScope ?? 3);
        if (dataScope <= 1) return AllScope;

        if (user.MemberId is not int memberId) return NoDepartmentScope;
        var myDeptIds = await _db.MemberDepartments.Where(x => x.MemberId == memberId)
            .Select(x => x.DepartmentId).Distinct().ToListAsync();
        if (myDeptIds.Count == 0) return NoDepartmentScope;

        var depts = await _db.Departments.Select(d => new { d.Id, d.ParentId }).ToListAsync();
        var byId = depts.ToDictionary(d => d.Id);
        var visible = new HashSet<int>();
        foreach (var did in myDeptIds)
        {
            if (!byId.TryGetValue(did, out var dept)) continue;
            visible.Add(did);
            if (dept.ParentId is int pid) visible.Add(pid); // 二级成员看一级直属数据
            if (dataScope == 2)
                foreach (var child in depts.Where(d => d.ParentId == did)) visible.Add(child.Id);
        }
        // 所属部门都已被删等异常情况：等同无部门，不放行空归属数据
        return visible.Count == 0 ? NoDepartmentScope : new Scope(false, visible.ToArray());
    }

    /// <summary>成员主部门 Id（无主部门取第一个所属部门，都没有返回 null）。新建数据填归属部门用。</summary>
    public async Task<int?> PrimaryDepartmentOfMemberAsync(int? memberId)
    {
        if (memberId is not int mid) return null;
        var rows = await _db.MemberDepartments.Where(x => x.MemberId == mid)
            .Select(x => new { x.DepartmentId, x.IsPrimary }).ToListAsync();
        if (rows.Count == 0) return null;
        return (rows.FirstOrDefault(x => x.IsPrimary) ?? rows[0]).DepartmentId;
    }

    /// <summary>账号对应成员的主部门 Id（账号未关联成员返回 null）。</summary>
    public async Task<int?> PrimaryDepartmentOfUserAsync(int userId)
    {
        var memberId = await _db.Users.Where(u => u.Id == userId).Select(u => u.MemberId).FirstOrDefaultAsync();
        return await PrimaryDepartmentOfMemberAsync(memberId);
    }
}
