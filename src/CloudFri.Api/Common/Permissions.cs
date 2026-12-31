namespace CloudFri.Api;

/// <summary>
/// 权限码目录（集中定义）：后端 [HasPermission] 拦截、种子预置角色、前端权限勾选树共用同一份清单。
/// 命名：模块:动作。功能权限（菜单/按钮/接口）+ 角色数据范围（DataScope，部门隔离）共用此目录。
/// </summary>
public static class Permissions
{
    public record PermDef(string Code, string Name, string Group);

    public static readonly PermDef[] All =
    {
        // 项目台账
        new("project:view", "查看项目", "项目台账"),
        new("project:create", "新增项目", "项目台账"),
        new("project:edit", "编辑项目（含团队/用章/文件上传）", "项目台账"),
        new("project:delete", "删除项目及文件", "项目台账"),
        new("project:export", "导出项目", "项目台账"),
        // 合同台账
        new("contract:view", "查看合同", "合同台账"),
        new("contract:create", "新增合同", "合同台账"),
        new("contract:edit", "编辑合同（含附件/关联项目）", "合同台账"),
        new("contract:delete", "删除合同", "合同台账"),
        new("contract:export", "导出合同", "合同台账"),
        // 收费台账
        new("fee:view", "查看收费/开票", "收费台账"),
        new("fee:create", "登记开票", "收费台账"),
        new("fee:edit", "编辑开票（含发票文件）", "收费台账"),
        new("fee:delete", "删除开票记录", "收费台账"),
        new("fee:confirm", "确认收款", "收费台账"),
        new("fee:export", "导出收费", "收费台账"),
        // 投标台账
        new("bid:view", "查看投标", "投标台账"),
        new("bid:create", "新增投标", "投标台账"),
        new("bid:edit", "编辑投标（含文件/生成项目）", "投标台账"),
        new("bid:delete", "删除投标及文件", "投标台账"),
        new("bid:export", "导出投标", "投标台账"),
        // 资料库
        new("library:view", "查看资料库", "资料库"),
        new("library:create", "上传资料", "资料库"),
        new("library:edit", "编辑资料", "资料库"),
        new("library:delete", "删除资料", "资料库"),
        // 流程模板
        new("form:view", "查看流程模板", "流程模板"),
        new("form:create", "填写流程表单", "流程模板"),
        new("form:edit", "编辑流程记录", "流程模板"),
        new("form:delete", "删除流程记录", "流程模板"),
        new("form:template", "流程模板管理（上传/改版/停用）", "流程模板"),
        // 工具与分析
        new("report:generate", "报告生成", "工具与分析"),
        new("feecalc:use", "收费测算", "工具与分析"),
        new("stats:view", "统计分析", "工具与分析"),
        // 组织与系统
        new("member:view", "查看成员名单", "组织与系统"),
        new("member:manage", "成员管理（含证件档案）", "组织与系统"),
        new("dept:manage", "部门管理", "组织与系统"),
        new("user:manage", "账号管理", "组织与系统"),
        new("role:manage", "角色权限管理", "组织与系统"),
        new("menu:manage", "菜单管理", "组织与系统"),
        new("settings:dict", "字典维护", "组织与系统"),
    };

    public static readonly string[] AllCodes = All.Select(x => x.Code).ToArray();
    public static bool IsValid(string code) => AllCodes.Contains(code);

    /// <summary>预置角色定义：Code 为种子幂等键；Permissions 为首次创建时写入的权限码（之后管理员改动不被种子覆盖，超级管理员除外）。
    /// DataScope 为预置数据范围（1=全部，2=本部门及下级，3=本部门），存量角色为空时种子补齐，之后管理员改动不被覆盖。</summary>
    public record PresetRole(string Code, string Name, int Sort, string Remark, string[] Permissions, int DataScope = 3);

    private static string[] Codes(params string[] prefixes) =>
        AllCodes.Where(c => prefixes.Any(p => c.StartsWith(p))).ToArray();

    private static readonly string[] BusinessAll = Codes("project:", "contract:", "fee:", "bid:", "library:", "form:")
        .Where(c => c != "form:template").ToArray();
    private static readonly string[] ViewAll = AllCodes.Where(c => c.EndsWith(":view")).ToArray();

    public static readonly PresetRole[] Presets =
    {
        new("super_admin", "超级管理员", 1, "全部权限，不可删除、不可改权限", AllCodes, 1),
        new("sys_admin", "系统管理员", 2, "成员/部门/字典/角色/账号管理，无业务写操作",
            ViewAll.Concat(new[] { "member:manage", "dept:manage", "user:manage", "role:manage", "menu:manage", "settings:dict", "stats:view", "form:template" }).Distinct().ToArray(), 1),
        new("dept_leader", "部门负责人", 3, "业务全权限（含删除与确认收款）",
            BusinessAll.Concat(new[] { "report:generate", "feecalc:use", "stats:view", "member:view" }).Distinct().ToArray(), 2),
        new("member", "普通成员", 4, "业务查看/新增/编辑，无删除、无确认收款",
            new[]
            {
                "project:view", "project:create", "project:edit", "project:export",
                "contract:view", "contract:create", "contract:edit", "contract:export",
                "fee:view", "fee:export",
                "bid:view", "bid:create", "bid:edit", "bid:export",
                "library:view", "library:create", "library:edit",
                "form:view", "form:create", "form:edit",
                "report:generate", "feecalc:use", "stats:view", "member:view"
            }),
        new("finance", "财务人员", 5, "收费/开票/确认收款全权限，项目合同只读",
            Codes("fee:").Concat(new[]
            {
                "project:view", "contract:view", "bid:view", "library:view", "form:view",
                "feecalc:use", "stats:view", "member:view"
            }).Distinct().ToArray()),
        new("readonly", "只读用户", 6, "仅查看",
            ViewAll.Concat(new[] { "stats:view" }).Distinct().ToArray()),
    };
}
