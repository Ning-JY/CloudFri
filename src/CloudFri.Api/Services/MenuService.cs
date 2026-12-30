using CloudFri.Api.Data;
using CloudFri.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace CloudFri.Api.Services;

/// <summary>
/// 菜单管理（仿 EnterpriseMS SysMenu）：菜单表驱动侧栏导航，路由本身不变。
/// 系统菜单/目录由种子按 Code 幂等写入（管理员改过的名称/排序/显隐/分组不被覆盖），不可删、可隐藏；
/// 自建目录可增删（删前须为空）。菜单只能挂在目录下或根级，目录只能在根级（两级导航）。
/// </summary>
public class MenuService
{
    private readonly AppDbContext _db;
    private readonly PermissionService _perm;
    public MenuService(AppDbContext db, PermissionService perm) { _db = db; _perm = perm; }

    /// <summary>种子菜单定义：Code 为幂等键；ParentCode 为所属目录；Permission 多个逗号分隔（任一命中可见），为空全员可见。
    /// Icon 为前端图标注册表键名（web/src/menuIcons.js），与原 Layout 写死菜单一致。</summary>
    public record MenuSeed(string Code, string? ParentCode, string Name, string? Path, string? Icon, int Sort, string? Permission, string Type);

    public static readonly MenuSeed[] Seeds =
    {
        new("dir-work", null, "工作", null, null, 1, null, "目录"),
        new("home", "dir-work", "工作台", "/", "home", 1, null, "菜单"),
        new("projects", "dir-work", "项目台账", "/projects", "list", 2, "project:view", "菜单"),
        new("contracts", "dir-work", "合同台账", "/contracts", "contract", 3, "contract:view", "菜单"),
        new("bids", "dir-work", "投标台账", "/bids", "target", 4, "bid:view", "菜单"),
        new("fees", "dir-work", "收费台账", "/fees", "fee", 5, "fee:view", "菜单"),
        new("dir-office", null, "办公", null, null, 2, null, "目录"),
        new("forms", "dir-office", "流程模板", "/forms", "form", 1, "form:view", "菜单"),
        new("library", "dir-office", "资料库", "/library", "library", 2, "library:view", "菜单"),
        new("members", "dir-office", "成员管理", "/members", "members", 3, "member:manage", "菜单"),
        new("report-gen", "dir-office", "报告生成", "/report-gen", "report", 4, "report:generate", "菜单"),
        new("dir-analysis", null, "分析", null, null, 3, null, "目录"),
        new("stats", "dir-analysis", "统计分析", "/stats", "stats", 1, "stats:view", "菜单"),
        new("fee-calc", "dir-analysis", "收费测算", "/fee-calc", "calc", 2, "feecalc:use", "菜单"),
        new("dir-system", null, "系统", null, null, 4, null, "目录"),
        new("settings", "dir-system", "基础设置", "/settings", "settings", 1,
            "dept:manage,user:manage,role:manage,menu:manage,settings:dict", "菜单"),
    };

    private static object Shape(Menu m) => new
    {
        m.Id, m.ParentId, m.Name, m.Path, m.Icon, m.Sort, m.Visible, m.Permission, m.Type, m.Code, m.IsSystem
    };

    /// <summary>当前用户可见菜单树（侧栏用）：隐藏的不显示；无对应权限码的不显示（超级管理员权限全量，但隐藏仍不显示）；
    /// 目录下无可见菜单时目录也不显示。返回两级：根级目录/菜单，目录带 Children。</summary>
    public async Task<object> TreeAsync(int userId)
    {
        var access = await _perm.GetAccessAsync(userId);
        var perms = access?.Permissions ?? Array.Empty<string>();
        bool Allowed(Menu m) => m.Visible && (string.IsNullOrWhiteSpace(m.Permission)
            || m.Permission.Split(',').Select(x => x.Trim()).Any(perms.Contains));
        var all = await _db.Menus.OrderBy(x => x.Sort).ThenBy(x => x.Id).ToListAsync();
        var roots = new List<object>();
        foreach (var root in all.Where(x => x.ParentId == null))
        {
            if (root.Type == "目录")
            {
                if (!root.Visible) continue;
                var children = all.Where(x => x.ParentId == root.Id && Allowed(x)).ToList();
                if (children.Count == 0) continue;
                roots.Add(new
                {
                    root.Id, root.Name, root.Icon, root.Sort, root.Type,
                    Children = children.Select(Shape).ToList()
                });
            }
            else if (Allowed(root))
            {
                roots.Add(new
                {
                    root.Id, root.Name, root.Path, root.Icon, root.Sort, root.Type,
                    Children = new List<object>()
                });
            }
        }
        return roots;
    }

    /// <summary>全部菜单平铺列表（菜单管理页用，含隐藏；前端按 ParentId 组树）。</summary>
    public async Task<object> ListAsync()
    {
        var all = await _db.Menus.OrderBy(x => x.Sort).ThenBy(x => x.Id).ToListAsync();
        return all.Select(Shape).ToList();
    }

    public record MenuReq(string Name, string? Icon, int Sort, bool Visible, int? ParentId);

    /// <summary>新建目录分组（系统菜单不可自建：Path 须对应真实路由，只允许加目录）。</summary>
    public async Task<(Menu? Menu, string? Error)> CreateDirectoryAsync(MenuReq req)
    {
        var name = req.Name?.Trim();
        if (string.IsNullOrWhiteSpace(name)) return (null, "目录名称不能为空");
        var m = new Menu
        {
            Name = name, Icon = string.IsNullOrWhiteSpace(req.Icon) ? "folder" : req.Icon.Trim(),
            Sort = req.Sort == 0 ? 99 : req.Sort, Visible = req.Visible,
            ParentId = null, Type = "目录", IsSystem = false
        };
        _db.Menus.Add(m);
        await _db.SaveChangesAsync();
        return (m, null);
    }

    /// <summary>编辑菜单/目录（名称/图标/排序/显隐/所属目录）。Path 与 Permission 为系统定义，不可改。</summary>
    public async Task<(Menu? Menu, string? Error)> UpdateAsync(int id, MenuReq req)
    {
        var m = await _db.Menus.FindAsync(id);
        if (m == null) return (null, null);
        var name = req.Name?.Trim();
        if (string.IsNullOrWhiteSpace(name)) return (null, "名称不能为空");
        if (m.Type == "目录")
        {
            if (req.ParentId != null) return (null, "目录只能放在根级");
        }
        else if (req.ParentId is int pid)
        {
            var parent = await _db.Menus.FindAsync(pid);
            if (parent == null || parent.Type != "目录") return (null, "菜单只能挂在目录下");
        }
        m.Name = name;
        m.Icon = string.IsNullOrWhiteSpace(req.Icon) ? m.Icon : req.Icon.Trim();
        m.Sort = req.Sort;
        m.Visible = req.Visible;
        m.ParentId = m.Type == "目录" ? null : req.ParentId;
        await _db.SaveChangesAsync();
        return (m, null);
    }

    /// <summary>删除：系统菜单/目录不可删（可隐藏）；自建目录下还有菜单时不可删（先移走）。</summary>
    public async Task<string?> DeleteAsync(int id)
    {
        var m = await _db.Menus.FindAsync(id);
        if (m == null) return "菜单不存在";
        if (m.IsSystem) return "系统菜单不可删除，可以隐藏";
        if (await _db.Menus.AnyAsync(x => x.ParentId == id))
            return "该目录下还有菜单，请先把菜单移到其他目录再删除";
        _db.Menus.Remove(m);
        await _db.SaveChangesAsync();
        return null;
    }
}
