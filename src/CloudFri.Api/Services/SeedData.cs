using CloudFri.Api.Data;
using CloudFri.Api.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CloudFri.Api.Services;

/// <summary>首次启动种子：管理员账号（密码来自配置 Seed:AdminPassword，生产必须用环境变量覆盖）、
/// 成员名单、字典、流程模板三件套。已存在数据时跳过。</summary>
public static class SeedData
{
    public static async Task RunAsync(AppDbContext db, IConfiguration cfg)
    {
        if (!await db.Users.AnyAsync())
        {
            var hasher = new PasswordHasher<User>();
            var admin = new User
            {
                UserName = cfg["Seed:AdminUser"] ?? "admin",
                DisplayName = "管理员",
                Role = "Admin"
            };
            admin.PasswordHash = hasher.HashPassword(admin, cfg["Seed:AdminPassword"] ?? "cloudfri123");
            db.Users.Add(admin);
        }

        if (!await db.Members.AnyAsync())
        {
            var people = new (string Name, string Gender)[]
            {
                ("甯金元", "M"), ("王建国", "M"), ("李秀英", "F"), ("张明轩", "M"), ("陈思远", "M"),
                ("刘春梅", "F"), ("赵雪", "F"), ("周强", "M"), ("吴敏", "F"), ("郑伟", "M"), ("林小雨", "F")
            };
            for (var i = 0; i < people.Length; i++)
                db.Members.Add(new Member { Name = people[i].Name, Gender = people[i].Gender, Sort = i + 1 });
        }

        if (!await db.Departments.AnyAsync())
        {
            db.Departments.Add(new Department { Name = "工程咨询事业部", Sort = 1 });
            db.Departments.Add(new Department { Name = "协作人员", Sort = 2 });
        }

        if (!await db.DictItems.AnyAsync())
        {
            var groups = new Dictionary<string, string[]>
            {
                ["BizType"] = new[] { "结算审核", "预算编制", "预算评审", "跟踪审计", "全过程咨询" },
                ["ProjectStatus"] = new[] { "编制中", "审核中", "已出报告", "已归档" },
                ["ContractType"] = new[] { "框架合同", "单项合同", "补充协议" },
                ["TeamRole"] = new[] { "项目负责人", "编制人", "审核人", "审定人", "配合人员" },
                ["DocCategory"] = new[] { "设计图纸", "隐蔽工程资料", "工作联系函", "会议纪要", "其他资料" },
                ["LibCategory"] = new[] { "规章制度", "规范文件", "标准图集", "其他资料", "扫描收件箱" }
            };
            foreach (var (g, names) in groups)
                for (var i = 0; i < names.Length; i++)
                    db.DictItems.Add(new DictItem { Group = g, Name = names[i], Sort = i + 1 });
        }

        // 证件类别（成员证件档案用）：存量库的字典种子不会重跑，每次启动幂等补齐（同扫描收件箱分类的口径）
        if (!await db.DictItems.AnyAsync(x => x.Group == "CertCategory"))
        {
            var certCats = new[] { "身份证", "毕业证", "职称证", "执业资格证", "其他" };
            for (var i = 0; i < certCats.Length; i++)
                db.DictItems.Add(new DictItem { Group = "CertCategory", Name = certCats[i], Sort = i + 1 });
        }

        // 专业类型（项目登记用）：同上，存量库幂等补齐，之后在字典维护里增删排序
        if (!await db.DictItems.AnyAsync(x => x.Group == "ProfessionalType"))
        {
            var profTypes = new[] { "土建", "安装", "市政", "园林", "水利", "公路", "其他" };
            for (var i = 0; i < profTypes.Length; i++)
                db.DictItems.Add(new DictItem { Group = "ProfessionalType", Name = profTypes[i], Sort = i + 1 });
        }

        // 用章类型 / 用章角色（项目用章情况用）：同上，存量库幂等补齐
        if (!await db.DictItems.AnyAsync(x => x.Group == "SealType"))
        {
            var sealTypes = new[] { "一级造价师", "二级造价师" };
            for (var i = 0; i < sealTypes.Length; i++)
                db.DictItems.Add(new DictItem { Group = "SealType", Name = sealTypes[i], Sort = i + 1 });
        }
        if (!await db.DictItems.AnyAsync(x => x.Group == "SealRole"))
        {
            var sealRoles = new[] { "编制人", "审核人" };
            for (var i = 0; i < sealRoles.Length; i++)
                db.DictItems.Add(new DictItem { Group = "SealRole", Name = sealRoles[i], Sort = i + 1 });
        }

        if (!await db.FormTemplates.AnyAsync())
        {
            db.FormTemplates.AddRange(
                new FormTemplate
                {
                    Key = "seal", Name = "盖章申请表", Code = "YZ", Sort = 1,
                    Desc = "对外报送、合同文件等用印申请，审批意见栏打印后手签。",
                    SchemaJson = """{"byKey":"applicant","fields":[{"k":"dept","lb":"申请部门","ph":"如：造价咨询一部"},{"k":"applicant","lb":"申请人","ph":"姓名"},{"k":"reason","lb":"用印事由","ph":"说明用印事由","w":2},{"k":"sealType","lb":"印章类别","type":"sel","opts":["公司公章","合同专用章","财务专用章","法人章"]},{"k":"copies","lb":"用印文件份数","ph":"如：3 份"},{"k":"docName","lb":"用印文件名称","ph":"文件名称","w":2},{"k":"sendTo","lb":"文件报送单位","ph":"报送单位"},{"k":"date","lb":"申请日期","type":"date"}],"opinions":["部门负责人意见","分管领导意见","总经理意见","印章保管员存档确认"]}"""
                },
                new FormTemplate
                {
                    Key = "expense", Name = "费用报销单", Code = "BX", Sort = 2,
                    Desc = "差旅、办公、招待等费用报销，含费用类别、票据张数与收款方式。",
                    SchemaJson = """{"byKey":"person","fields":[{"k":"person","lb":"报销人","ph":"姓名"},{"k":"dept","lb":"所属部门","ph":"如：造价咨询二部"},{"k":"reason","lb":"报销事由","ph":"说明报销事由","w":2},{"k":"cat","lb":"费用类别","type":"sel","opts":["差旅费","办公费","业务招待费","交通费","其他"]},{"k":"amount","lb":"报销金额（元）","ph":"0.00"},{"k":"bills","lb":"票据张数","ph":"如：5 张"},{"k":"payway","lb":"收款方式","type":"sel","opts":["银行转账","现金","冲抵借款"]},{"k":"date","lb":"报销日期","type":"date"}],"opinions":["部门负责人意见","财务审核意见","总经理意见"]}"""
                },
                new FormTemplate
                {
                    Key = "leave", Name = "请假申请表", Code = "QJ", Sort = 3,
                    Desc = "事假、病假、年休假、调休等请假申请。",
                    SchemaJson = """{"byKey":"name","fields":[{"k":"name","lb":"申请人","ph":"姓名"},{"k":"dept","lb":"所属部门","ph":"部门"},{"k":"kind","lb":"请假类别","type":"sel","opts":["事假","病假","年休假","调休","其他"]},{"k":"days","lb":"请假天数","ph":"如：2 天"},{"k":"range","lb":"请假时间","ph":"如：10月28日—10月29日","w":2},{"k":"reason","lb":"请假事由","ph":"说明事由","w":2},{"k":"date","lb":"申请日期","type":"date"}],"opinions":["部门负责人意见","分管领导意见"]}"""
                });
        }


        // 用印申请表 Word 模板试点（幂等：已存在不覆盖管理员改动）。
        // 样表已填内容已替换为 {{字段}} 占位符，意见栏保留空白签名区；申请部门/经办人拆两字段自动带入。
        if (!await db.FormTemplates.AnyAsync(x => x.Key == "yongyin"))
        {
            var srcPath = Path.Combine(AppContext.BaseDirectory, "Templates", "yongyin-template.docx");
            if (File.Exists(srcPath))
            {
                var bytes = await File.ReadAllBytesAsync(srcPath);
                var tpl = new FormTemplate
                {
                    Key = "yongyin", Name = "用印申请表", Code = "YY", Kind = "docx", SchemaJson = "{}",
                    Desc = "Word 模板：在线填写、预览打印，意见栏打印后手签。模板改版在流程页模板管理里重新上传。",
                    Sort = 0
                };
                db.FormTemplates.Add(tpl);
                await db.SaveChangesAsync();
                var storageRoot = Path.GetFullPath(cfg["Storage:Root"] ?? "storage");
                var dir = Path.Combine(storageRoot, "form-templates");
                Directory.CreateDirectory(dir);
                var stored = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".docx");
                await File.WriteAllBytesAsync(stored, bytes);
                var fields = new[]
                {
                    new FormService.FieldCfg("用印事由", "textarea", true),
                    new FormService.FieldCfg("印章类别", "select", true,
                        new List<string> { "公司公章", "合同专用章", "财务专用章", "法人章" }),
                    new FormService.FieldCfg("用印文件份数", "number", true),
                    new FormService.FieldCfg("申请部门", "text", false, null, null, "department"),
                    new FormService.FieldCfg("经办人", "text", false, null, null, "user"),
                    new FormService.FieldCfg("文件报送单位", "text", true),
                    new FormService.FieldCfg("文件主要内容", "textarea", true)
                };
                var ver = new FormTemplateVersion
                {
                    TemplateId = tpl.Id, Version = 1, StoredPath = stored,
                    OriginalFileName = "用印申请表.docx",
                    FieldsJson = System.Text.Json.JsonSerializer.Serialize(fields,
                        new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase }),
                    PreviewHtml = DocxTemplate.PreviewHtml(bytes)
                };
                db.FormTemplateVersions.Add(ver);
                await db.SaveChangesAsync();
                tpl.CurrentVersionId = ver.Id;
                await db.SaveChangesAsync();
            }
        }

        // 用印申请表在线设计版种子（与 Word 版共存对比；幂等，已存在不覆盖管理员改动）。
        if (!await db.FormTemplates.AnyAsync(x => x.Key == "yongyin-design"))
        {
            var tpl = new FormTemplate
            {
                Key = "yongyin-design", Name = "用印申请表（在线设计版）", Code = "YY", Kind = "design",
                SchemaJson = "{}", Sort = 0,
                Desc = "在线设计版：版式在系统里设计、所见即所得，意见栏打印后手签。改版在模板管理里打开设计器。"
            };
            db.FormTemplates.Add(tpl);
            await db.SaveChangesAsync();
            var fields = new[]
            {
                new FormService.FieldCfg("用印事由", "textarea", true),
                new FormService.FieldCfg("印章类别", "select", true,
                    new List<string> { "公司公章", "合同专用章", "财务专用章", "法人章" }),
                new FormService.FieldCfg("用印文件份数", "number", true),
                new FormService.FieldCfg("申请部门", "text", false, null, null, "department"),
                new FormService.FieldCfg("经办人", "text", false, null, null, "user"),
                new FormService.FieldCfg("文件报送单位", "text", true),
                new FormService.FieldCfg("文件主要内容", "textarea", true)
            };
            var ver = new FormTemplateVersion
            {
                TemplateId = tpl.Id, Version = 1, StoredPath = "", PreviewHtml = "",
                FieldsJson = System.Text.Json.JsonSerializer.Serialize(fields,
                    new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase }),
                DesignJson = """{"version": 2, "fontSize": 14, "blocks": [{"type": "heading", "text": "宜宾规划设计咨询集团有限公司", "font": "微软雅黑", "fontSize": 20, "bold": false, "align": "center", "marginTop": 0, "marginBottom": 2}, {"type": "heading", "text": "用印申请表", "font": "微软雅黑", "fontSize": 22, "bold": false, "align": "center", "marginTop": 0, "marginBottom": 14}, {"type": "table", "colWidths": [22, 28, 22, 28], "cellPadding": 9, "rows": [{"height": 52, "cells": [{"kind": "label", "text": "用印事由", "colspan": 1, "rowspan": 1, "hidden": false, "align": "left", "bold": false, "font": "仿宋", "fontSize": 16}, {"kind": "field", "text": "", "field": "用印事由", "colspan": 3, "rowspan": 1, "hidden": false, "align": "left", "bold": false, "font": "仿宋", "fontSize": 16}, {"kind": "blank", "text": "", "colspan": 1, "rowspan": 1, "hidden": true}, {"kind": "blank", "text": "", "colspan": 1, "rowspan": 1, "hidden": true}]}, {"height": 44, "cells": [{"kind": "label", "text": "印章类别", "colspan": 1, "rowspan": 1, "hidden": false, "align": "left", "bold": false, "font": "仿宋", "fontSize": 16}, {"kind": "field", "text": "", "field": "印章类别", "colspan": 1, "rowspan": 1, "hidden": false, "align": "left", "bold": false, "font": "仿宋", "fontSize": 16}, {"kind": "label", "text": "用印文件份数", "colspan": 1, "rowspan": 1, "hidden": false, "align": "left", "bold": false, "font": "仿宋", "fontSize": 16}, {"kind": "field", "text": "", "field": "用印文件份数", "colspan": 1, "rowspan": 1, "hidden": false, "align": "left", "bold": false, "font": "仿宋", "fontSize": 16}]}, {"height": 44, "cells": [{"kind": "label", "text": "申请部门", "colspan": 1, "rowspan": 1, "hidden": false, "align": "left", "bold": false, "font": "仿宋", "fontSize": 16}, {"kind": "field", "text": "", "field": "申请部门", "colspan": 1, "rowspan": 1, "hidden": false, "align": "left", "bold": false, "font": "仿宋", "fontSize": 16}, {"kind": "label", "text": "经办人", "colspan": 1, "rowspan": 1, "hidden": false, "align": "left", "bold": false, "font": "仿宋", "fontSize": 16}, {"kind": "field", "text": "", "field": "经办人", "colspan": 1, "rowspan": 1, "hidden": false, "align": "left", "bold": false, "font": "仿宋", "fontSize": 16}]}, {"height": 44, "cells": [{"kind": "label", "text": "文件报送单位", "colspan": 1, "rowspan": 1, "hidden": false, "align": "left", "bold": false, "font": "仿宋", "fontSize": 16}, {"kind": "field", "text": "", "field": "文件报送单位", "colspan": 3, "rowspan": 1, "hidden": false, "align": "left", "bold": false, "font": "仿宋", "fontSize": 16}, {"kind": "blank", "text": "", "colspan": 1, "rowspan": 1, "hidden": true}, {"kind": "blank", "text": "", "colspan": 1, "rowspan": 1, "hidden": true}]}, {"height": 76, "cells": [{"kind": "label", "text": "文件主要内容", "colspan": 1, "rowspan": 1, "hidden": false, "align": "left", "bold": false, "font": "仿宋", "fontSize": 16}, {"kind": "field", "text": "", "field": "文件主要内容", "colspan": 3, "rowspan": 1, "hidden": false, "align": "left", "bold": false, "font": "仿宋", "fontSize": 16}, {"kind": "blank", "text": "", "colspan": 1, "rowspan": 1, "hidden": true}, {"kind": "blank", "text": "", "colspan": 1, "rowspan": 1, "hidden": true}]}]}, {"type": "sign", "cols": [{"label": "部门负责人意见："}, {"label": "分管领导意见："}], "height": 110, "showDate": true, "bordered": true, "font": "仿宋", "fontSize": 16, "bold": false}, {"type": "sign", "cols": [{"label": "总经理意见："}, {"label": "董事长意见："}], "height": 110, "showDate": true, "bordered": true, "font": "仿宋", "fontSize": 16, "bold": false}, {"type": "sign", "cols": [{"label": "印章保管员存档签字确认："}], "height": 84, "showDate": true, "bordered": true, "font": "仿宋", "fontSize": 16, "bold": false}, {"type": "text", "text": "备注：部门填写初审意见，领导签署审批意见。", "font": "黑体", "fontSize": 14, "bold": false, "align": "left", "marginTop": 8, "marginBottom": 0}]}"""
            };
            db.FormTemplateVersions.Add(ver);
            await db.SaveChangesAsync();
            tpl.CurrentVersionId = ver.Id;
            await db.SaveChangesAsync();
        }

        // Excel 财务表种子（资金支付/差旅费报销/开票申请）：幂等，已存在不覆盖管理员改动。
        // 样本空白处已改 {{字段}} 占位，合计小写求和、合计大写自动转换，审批签字区保留空白。
        await SeedXlsxTemplateAsync(db, cfg, "zijin-zhifu", "资金支付通用审批单", "ZF",
            "Excel 模板：摘要/金额明细自动合计并生成大写，审批签字栏打印后手签。改版在模板管理里重新上传。",
            "zijin-zhifu-template.xlsx", "资金支付通用审批单.xlsx", ZijinFields());
        await SeedXlsxTemplateAsync(db, cfg, "chailv-baoxiao", "差旅费报销单", "CL",
            "Excel 模板（横向）：差旅明细 8 行，伙食/公杂/交通/住宿/其它金额自动合计并生成大写，签字栏打印后手签。",
            "chailv-baoxiao-template.xlsx", "差旅费报销单.xlsx", ChailvFields());
        await SeedXlsxTemplateAsync(db, cfg, "kaipiao", "开票申请单", "KP",
            "Excel 模板：合同金额大写自动生成，审批流程签字栏打印后手签。改版在模板管理里重新上传。",
            "kaipiao-template.xlsx", "开票申请单.xlsx", KaipiaoFields());

        await db.SaveChangesAsync();

        await EnsureDepartmentsAndRolesAsync(db);
        await EnsureMenusAsync(db);
        await BackfillDepartmentIdsAsync(db);
    }

private static List<FormService.FieldCfg> ZijinFields()
    {
        var fields = new List<FormService.FieldCfg>
        {
            new("申请部门", "text", false, null, null, "department"),
            new("填表日期", "date", false, null, null, "today")
        };
        for (var i = 1; i <= 5; i++)
        {
            fields.Add(new FormService.FieldCfg($"摘要{i}", "text"));
            fields.Add(new FormService.FieldCfg($"金额{i}", "number"));
        }
        fields.Add(new FormService.FieldCfg("合计小写", "calc", false, null, null, null,
            new FormCalc.CalcCfg("sum", Enumerable.Range(1, 5).Select(i => $"金额{i}").ToList())));
        fields.Add(new FormService.FieldCfg("合计大写", "calc", false, null, null, null,
            new FormCalc.CalcCfg("upper", null, "合计小写")));
        fields.Add(new FormService.FieldCfg("备注", "textarea"));
        fields.Add(new FormService.FieldCfg("收款单位", "text", true));
        fields.Add(new FormService.FieldCfg("账户", "text"));
        fields.Add(new FormService.FieldCfg("开户银行", "text"));
        fields.Add(new FormService.FieldCfg("经办人", "text", false, null, null, "user"));
        return fields;
    }

    private static List<FormService.FieldCfg> ChailvFields()
    {
        var fields = new List<FormService.FieldCfg>
        {
            new("报销部门", "text", false, null, null, "department"),
            new("报销日期", "date", false, null, null, "today"),
            new("单据张数", "number"),
            new("出差人", "text", false, null, null, "user"),
            new("出差事由", "textarea", true)
        };
        var cols = new (string Name, string Type)[]
        {
            ("起日", "text"), ("止日", "text"), ("出发地", "text"), ("到达地", "text"),
            ("天数", "number"), ("职别", "text"), ("人数", "number"),
            ("伙食标准", "number"), ("伙食金额", "number"), ("公杂标准", "number"), ("公杂金额", "number"),
            ("交通票数", "number"), ("交通金额", "number"), ("住宿票数", "number"), ("住宿金额", "number"),
            ("其它票数", "number"), ("其它金额", "number")
        };
        for (var i = 1; i <= 8; i++)
            foreach (var (name, type) in cols)
                fields.Add(new FormService.FieldCfg($"{name}{i}", type));
        var amountFields = new[] { "伙食金额", "公杂金额", "交通金额", "住宿金额", "其它金额" }
            .SelectMany(n => Enumerable.Range(1, 8).Select(i => $"{n}{i}")).ToList();
        fields.Add(new FormService.FieldCfg("合计小写", "calc", false, null, null, null,
            new FormCalc.CalcCfg("sum", amountFields)));
        fields.Add(new FormService.FieldCfg("合计大写", "calc", false, null, null, null,
            new FormCalc.CalcCfg("upper", null, "合计小写")));
        return fields;
    }

    private static List<FormService.FieldCfg> KaipiaoFields() => new()
    {
        new("申请部门", "text", false, null, null, "department"),
        new("申请日期", "date", false, null, null, "today"),
        new("发票种类", "select", true, new List<string> { "增值税专用发票", "增值税普通发票" }),
        new("甲方单位", "text", true),
        new("纳税人识别号", "text"),
        new("项目名称", "text", true),
        new("合同金额", "number", true),
        new("合同金额大写", "calc", false, null, null, null,
            new FormCalc.CalcCfg("upper", null, "合同金额")),
        new("合同编号", "text"),
        new("累计已开票金额", "number"),
        new("本次开票金额", "number", true),
        new("备注", "textarea")
    };

    /// <summary>Excel 种子模板落库（幂等）：模板文件随程序发布在 Templates/，首次启动拷入 storage。</summary>
    private static async Task SeedXlsxTemplateAsync(AppDbContext db, IConfiguration cfg,
        string key, string name, string code, string desc, string templateFile,
        string originalFileName, List<FormService.FieldCfg> fields)
    {
        if (await db.FormTemplates.AnyAsync(x => x.Key == key)) return;
        var srcPath = Path.Combine(AppContext.BaseDirectory, "Templates", templateFile);
        if (!File.Exists(srcPath)) return;
        var bytes = await File.ReadAllBytesAsync(srcPath);
        var tpl = new FormTemplate
        {
            Key = key, Name = name, Code = code, Kind = "xlsx", SchemaJson = "{}",
            Desc = desc, Sort = 0
        };
        db.FormTemplates.Add(tpl);
        await db.SaveChangesAsync();
        var storageRoot = Path.GetFullPath(cfg["Storage:Root"] ?? "storage");
        var dir = Path.Combine(storageRoot, "form-templates");
        Directory.CreateDirectory(dir);
        var stored = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".xlsx");
        await File.WriteAllBytesAsync(stored, bytes);
        var ver = new FormTemplateVersion
        {
            TemplateId = tpl.Id, Version = 1, StoredPath = stored,
            OriginalFileName = originalFileName,
            FieldsJson = System.Text.Json.JsonSerializer.Serialize(fields,
                new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase }),
            PreviewHtml = XlsxTemplate.PreviewHtml(bytes)
        };
        db.FormTemplateVersions.Add(ver);
        await db.SaveChangesAsync();
        tpl.CurrentVersionId = ver.Id;
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// 权限管理第一步种子（幂等，每次启动执行）：
    /// 1) 部门两级：尚无任何二级部门时，建一级部门「宜宾项目策划咨询有限公司」并把现有部门挂到它下；
    ///    已有二级部门则跳过（之后新建的一级部门不会被误挂，公司改名也不会重复建）。
    /// 2) 预置 6 个角色：按 Code 幂等创建，权限码仅首次创建时写入（管理员后续改动不被覆盖）；
    ///    超级管理员权限每次补齐为全量（其权限不可改）。
    /// 3) 存量用户映射：无任何角色的用户，旧 Role=Admin → 超级管理员，否则 → 普通成员。
    /// </summary>
    private static async Task EnsureDepartmentsAndRolesAsync(AppDbContext db)
    {
        if (!await db.Departments.AnyAsync(x => x.ParentId != null))
        {
            var root = await db.Departments.FirstOrDefaultAsync(x => x.Name == "宜宾项目策划咨询有限公司");
            if (root == null)
            {
                root = new Department { Name = "宜宾项目策划咨询有限公司", Sort = 0, ParentId = null };
                db.Departments.Add(root);
                await db.SaveChangesAsync();
            }
            var others = await db.Departments.Where(x => x.Id != root.Id && x.ParentId == null).ToListAsync();
            foreach (var d in others) d.ParentId = root.Id;
            if (others.Count > 0) await db.SaveChangesAsync();
        }

        foreach (var preset in Permissions.Presets)
        {
            var role = await db.Roles.FirstOrDefaultAsync(x => x.Code == preset.Code);
            if (role == null)
            {
                role = new Role
                {
                    Name = preset.Name, Code = preset.Code, Sort = preset.Sort,
                    Remark = preset.Remark, IsSystem = preset.Code == "super_admin",
                    DataScope = preset.DataScope
                };
                db.Roles.Add(role);
                await db.SaveChangesAsync();
                foreach (var code in preset.Permissions)
                    db.RolePermissions.Add(new RolePermission { RoleId = role.Id, Permission = code });
                await db.SaveChangesAsync();
            }
            else
            {
                // 存量预置角色数据范围为空时按预置默认补齐（管理员改过的不覆盖）
                if (role.DataScope == null)
                {
                    role.DataScope = preset.DataScope;
                    await db.SaveChangesAsync();
                }
                if (role.IsSystem)
                {
                var have = await db.RolePermissions.Where(x => x.RoleId == role.Id)
                    .Select(x => x.Permission).ToListAsync();
                foreach (var code in Permissions.AllCodes.Except(have))
                    db.RolePermissions.Add(new RolePermission { RoleId = role.Id, Permission = code });
                await db.SaveChangesAsync();
                }
            }
        }

        // menu:manage 为第二步新增权限码：尚无任何角色拥有时补给系统管理员（管理员之后可自行调整，
        // 只要还有角色拥有该码就不会被种子重复补回）
        if (!await db.RolePermissions.AnyAsync(x => x.Permission == "menu:manage"))
        {
            var sysAdmin = await db.Roles.FirstOrDefaultAsync(x => x.Code == "sys_admin");
            if (sysAdmin != null)
            {
                db.RolePermissions.Add(new RolePermission { RoleId = sysAdmin.Id, Permission = "menu:manage" });
                await db.SaveChangesAsync();
            }
        }

        // form:template 为 Word 模板管理新增权限码：尚无非超级角色拥有时补给系统管理员
        var superRoleId = await db.Roles.Where(x => x.Code == "super_admin").Select(x => x.Id).FirstOrDefaultAsync();
        if (!await db.RolePermissions.AnyAsync(x => x.Permission == "form:template" && x.RoleId != superRoleId))
        {
            var sysAdmin2 = await db.Roles.FirstOrDefaultAsync(x => x.Code == "sys_admin");
            if (sysAdmin2 != null && !await db.RolePermissions.AnyAsync(x => x.RoleId == sysAdmin2.Id && x.Permission == "form:template"))
            {
                db.RolePermissions.Add(new RolePermission { RoleId = sysAdmin2.Id, Permission = "form:template" });
                await db.SaveChangesAsync();
            }
        }

        var super = await db.Roles.FirstAsync(x => x.Code == "super_admin");
        var member = await db.Roles.FirstAsync(x => x.Code == "member");
        var usersNoRole = await db.Users
            .Where(u => !db.UserRoles.Any(ur => ur.UserId == u.Id)).ToListAsync();
        foreach (var u in usersNoRole)
            db.UserRoles.Add(new UserRole { UserId = u.Id, RoleId = u.Role == "Admin" ? super.Id : member.Id });
        if (usersNoRole.Count > 0) await db.SaveChangesAsync();
    }

    /// <summary>
    /// 菜单表种子（幂等，每次启动执行）：按 Code 补齐系统目录/菜单，缺哪个补哪个；
    /// 已存在的只校正 Path/Permission/Type（系统定义），名称/图标/排序/显隐/所属目录保留管理员改动。
    /// </summary>
    private static async Task EnsureMenusAsync(AppDbContext db)
    {
        var existing = await db.Menus.Where(x => x.Code != null).ToDictionaryAsync(x => x.Code!);
        // 先建目录再建菜单（菜单要挂目录 Id）
        foreach (var seed in MenuService.Seeds.Where(x => x.Type == "目录"))
        {
            if (existing.ContainsKey(seed.Code)) continue;
            var dir = new Menu
            {
                Code = seed.Code, Name = seed.Name, Icon = seed.Icon, Sort = seed.Sort,
                Type = "目录", IsSystem = true, Visible = true
            };
            db.Menus.Add(dir);
            await db.SaveChangesAsync();
            existing[seed.Code] = dir;
        }
        var changed = false;
        foreach (var seed in MenuService.Seeds.Where(x => x.Type == "菜单"))
        {
            int? parentId = seed.ParentCode != null && existing.TryGetValue(seed.ParentCode, out var par) ? par.Id : null;
            if (!existing.TryGetValue(seed.Code, out var menu))
            {
                db.Menus.Add(new Menu
                {
                    Code = seed.Code, ParentId = parentId, Name = seed.Name, Path = seed.Path,
                    Icon = seed.Icon, Sort = seed.Sort, Permission = seed.Permission,
                    Type = "菜单", IsSystem = true, Visible = true
                });
                changed = true;
            }
            else if (menu.Path != seed.Path || menu.Permission != seed.Permission || menu.Type != "菜单")
            {
                menu.Path = seed.Path;
                menu.Permission = seed.Permission;
                menu.Type = "菜单";
                changed = true;
            }
        }
        if (changed) await db.SaveChangesAsync();
    }

    /// <summary>
    /// 存量业务数据归属部门回填（幂等，每次启动只补 DepartmentId 为空的）：
    /// 项目/投标按负责人主部门；合同按关联项目归属（主合同关联优先），再按创建人账号对应成员主部门；
    /// 资料库按上传人账号（用户名/显示名匹配）对应成员主部门。
    /// 回填不了的保持为空 = 全员可见，避免数据突然消失。
    /// </summary>
    private static async Task BackfillDepartmentIdsAsync(AppDbContext db)
    {
        var scope = new DataScopeService(db);
        var changed = false;

        foreach (var p in await db.Projects.Where(x => x.DepartmentId == null && x.OwnerMemberId != null).ToListAsync())
        {
            p.DepartmentId = await scope.PrimaryDepartmentOfMemberAsync(p.OwnerMemberId);
            if (p.DepartmentId != null) changed = true;
        }
        foreach (var b in await db.Bids.Where(x => x.DepartmentId == null && x.OwnerMemberId != null).ToListAsync())
        {
            b.DepartmentId = await scope.PrimaryDepartmentOfMemberAsync(b.OwnerMemberId);
            if (b.DepartmentId != null) changed = true;
        }
        if (changed) { await db.SaveChangesAsync(); changed = false; }

        // 合同：先按关联项目归属（主关联优先，其次任一有关联归属的项目）
        var contracts = await db.Contracts.Where(x => x.DepartmentId == null).ToListAsync();
        if (contracts.Count > 0)
        {
            var links = await (from pc in db.ProjectContracts
                               join p in db.Projects on pc.ProjectId equals p.Id
                               where p.DepartmentId != null
                               select new { pc.ContractId, pc.IsPrimary, DeptId = p.DepartmentId!.Value }).ToListAsync();
            var users = await db.Users.Select(u => new { u.UserName, u.DisplayName, u.MemberId }).ToListAsync();
            foreach (var c in contracts)
            {
                var link = links.Where(l => l.ContractId == c.Id)
                    .OrderByDescending(l => l.IsPrimary).FirstOrDefault();
                if (link != null) { c.DepartmentId = link.DeptId; changed = true; continue; }
                var creator = users.FirstOrDefault(u => u.DisplayName == c.CreatedBy || u.UserName == c.CreatedBy);
                c.DepartmentId = await scope.PrimaryDepartmentOfMemberAsync(creator?.MemberId);
                if (c.DepartmentId != null) changed = true;
            }
        }

        // 资料库：上传人存的是登录用户名（扫描收件箱为「扫描仪」，匹配不到保持为空=全员可见）
        var docs = await db.LibraryDocs.Where(x => x.DepartmentId == null && x.UploadedBy != null).ToListAsync();
        if (docs.Count > 0)
        {
            var users = await db.Users.Select(u => new { u.UserName, u.DisplayName, u.MemberId }).ToListAsync();
            foreach (var d in docs)
            {
                var uploader = users.FirstOrDefault(u => u.UserName == d.UploadedBy || u.DisplayName == d.UploadedBy);
                d.DepartmentId = await scope.PrimaryDepartmentOfMemberAsync(uploader?.MemberId);
                if (d.DepartmentId != null) changed = true;
            }
        }
        if (changed) await db.SaveChangesAsync();
    }
}
