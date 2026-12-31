namespace CloudFri.Api.Entities;

/// <summary>登录账号。Role: Admin / Member。MemberId 关联成员名单（可空）。</summary>
public class User
{
    public int Id { get; set; }
    public string UserName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Role { get; set; } = "Member";
    public int? MemberId { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    /// <summary>最后一次登录成功的时间与来源 IP（登录时写入，账号管理展示）。</summary>
    public DateTime? LastLoginAt { get; set; }
    public string? LastLoginIp { get; set; }
}

/// <summary>成员名单（负责人/团队成员）。Gender: M / F，用于头像。</summary>
public class Member
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Gender { get; set; } = "M";
    /// <summary>职务（如：部长/项目负责人/造价工程师），人员详情页展示。</summary>
    public string? Title { get; set; }
    public string? Phone { get; set; }
    public string? Remark { get; set; }
    public string? AvatarPath { get; set; }
    public bool IsActive { get; set; } = true;
    public int Sort { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>
/// 成员证件档案：一份证件一条（身份证/毕业证/职称证/执业资格证等，类别走字典 CertCategory）。
/// ExpiryDate 为空表示长期有效；扫描件一份（FileName/StoredPath/SizeBytes），重传替换。
/// </summary>
public class MemberCert
{
    public int Id { get; set; }
    public int MemberId { get; set; }
    public string Category { get; set; } = "";
    public string Name { get; set; } = "";
    public string? CertNo { get; set; }
    public DateOnly? IssueDate { get; set; }
    public DateOnly? ExpiryDate { get; set; }
    public string? Remark { get; set; }
    public string? FileName { get; set; }
    public string? StoredPath { get; set; }
    public long? SizeBytes { get; set; }
    public string? UploadedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>
/// 项目台账。金额单位：万元。
/// SubmitAmount 按业务类型语义：送审金额 / 控制价 / 预算价 / 建安造价；ApprovedAmount 为审定金额（审核类）。
/// Fee 为咨询费应收（元），已收由 Receipts 汇总。
/// </summary>
public class Project
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Client { get; set; } = "";
    public string? ContactName { get; set; }
    public string? ContactPhone { get; set; }
    public string BizType { get; set; } = "结算审核";
    /// <summary>专业类型（土建/安装/市政等，字典 ProfessionalType 维护，选填）。</summary>
    public string? ProfessionalType { get; set; }
    public string? Scale { get; set; }
    public string Status { get; set; } = "编制中";
    public int? OwnerMemberId { get; set; }
    /// <summary>归属部门（数据权限隔离用）：新建时填创建人主部门，存量按负责人主部门回填；为空 = 全员可见。</summary>
    public int? DepartmentId { get; set; }
    public DateOnly? AcceptedDate { get; set; }
    public DateOnly? DueDate { get; set; }
    public DateOnly? ReportDate { get; set; }
    public string? ReportNo { get; set; }
    /// <summary>归档编号（状态改「已归档」时手动填写）。</summary>
    public string? ArchiveNo { get; set; }
    public decimal? SubmitAmount { get; set; }
    public decimal? ApprovedAmount { get; set; }
    /// <summary>预算评审送审金额（万元，仅预算评审类用）：委托方送审价，审减率＝(送审-预算)/送审，预算即 SubmitAmount。</summary>
    public decimal? ReviewSubmitAmount { get; set; }
    public decimal Fee { get; set; }
    public string? Description { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
    /// <summary>创建人（登录账号显示名，新建时写入）。</summary>
    public string? CreatedBy { get; set; }
}

/// <summary>项目团队分工。Role：项目负责人/编制人/审核人/审定人/配合人员。Duty 为人员职责说明。Share 为工作占比 %。</summary>
public class ProjectMember
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public int MemberId { get; set; }
    public string Role { get; set; } = "编制人";
    public string? Duty { get; set; }
    public decimal Share { get; set; }
}

/// <summary>项目用章情况（与团队分工分开维护）：盖章人员 + 用章类型 + 用章角色。
/// 人员二选一：MemberId 选系统成员，或 PersonName 手填外部人员姓名（成员优先展示）。
/// SealType 走字典 SealType（一级造价师/二级造价师…），Role 走字典 SealRole（编制人/审核人…）。</summary>
public class ProjectSeal
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public int? MemberId { get; set; }
    public string? PersonName { get; set; }
    public string SealType { get; set; } = "一级造价师";
    public string Role { get; set; } = "编制人";
    public int Sort { get; set; }
}

/// <summary>合同。Type：框架合同/单项合同/补充协议。Amount 为空表示按实结算（框架合同）。</summary>
public class Contract
{
    public int Id { get; set; }
    public string No { get; set; } = "";
    public string Name { get; set; } = "";
    public string Type { get; set; } = "单项合同";
    public string? PartyA { get; set; }
    public decimal? Amount { get; set; }
    public string? AmountNote { get; set; }
    public DateOnly? SignDate { get; set; }
    public string? Status { get; set; }
    /// <summary>归属部门（数据权限隔离用）：新建时填创建人主部门，存量按关联项目/创建人回填；为空 = 全员可见。</summary>
    public int? DepartmentId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    /// <summary>创建人（登录账号显示名，新建时写入）。</summary>
    public string? CreatedBy { get; set; }
}

/// <summary>项目-合同多对多关联。IsPrimary 标记主合同。</summary>
public class ProjectContract
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public int ContractId { get; set; }
    public bool IsPrimary { get; set; }
}

/// <summary>开票/收款记录。Amount 单位：元，为整张票金额。ContractId 为所属合同（可空）；ProjectId 为主项目（兼容旧口径），各项目分摊见 ReceiptAllocation。</summary>
public class Receipt
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public int? ContractId { get; set; }
    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }
    public string? Method { get; set; }
    public string? Handler { get; set; }
    public string? Note { get; set; }
    /// <summary>开票/收款两段式（v1.1，仿 EnterpriseMS）：登记时为开票（Date=开票日期、InvoiceNo=发票号），
    /// 确认收款后 IsReceived=true 并记 ReceivedDate；「已收」汇总只计 IsReceived 的记录。</summary>
    public string? InvoiceNo { get; set; }
    /// <summary>开票单位（单独存字段，选合同时默认带出甲方、可改）。</summary>
    public string? Issuer { get; set; }
    /// <summary>发票文件（电子发票 PDF/图片，挂在开票记录上）：文件名/存储路径/大小，未上传为空。</summary>
    public string? InvoiceFileName { get; set; }
    public string? InvoiceStoredPath { get; set; }
    public long? InvoiceSizeBytes { get; set; }
    public bool IsReceived { get; set; }
    public DateOnly? ReceivedDate { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>开票分摊：一张票可关联多个项目，每项目手动填分摊金额，分摊合计须等于整票金额。
/// 项目维度已开票/已收按分摊归集；发票文件挂在 Receipt 上，各项目预览同一张票。</summary>
public class ReceiptAllocation
{
    public int Id { get; set; }
    public int ReceiptId { get; set; }
    public int ProjectId { get; set; }
    /// <summary>分摊金额（元）；为空表示关联了该项目但未填分摊（整票只挂合同口径），
    /// 项目详情仍展示这张票，分摊金额显示未填，汇总不计。</summary>
    public decimal? Amount { get; set; }
}

/// <summary>
/// 成果文件（软件版/文档版/报告）。三类成果同属一个整体版本（DeliverableSet）：
/// 点「新增版本」时当前版本的三类文件一起转历史。Version 为同一版本集合同一分类内的序号；SetId 为空的是整体版本功能上线前的旧文件，按 V1 处理。
/// </summary>
public class ProjectFile
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public string Category { get; set; } = "Software"; // Software / Document / Report
    public string FileName { get; set; } = "";
    public string StoredPath { get; set; } = "";
    public long SizeBytes { get; set; }
    public int Version { get; set; } = 1;
    public int? SetId { get; set; }
    public string? UploadedBy { get; set; }
    public DateTime UploadedAt { get; set; } = DateTime.Now;
}

/// <summary>成果整体版本：一次交付 = 一个版本（软件版+文档版+报告）。IsFinal 为「设为最终版」标记：被标记的历史版本重新成为当前版本（承接后续上传），无标记时当前版本为版本号最大者。</summary>
public class DeliverableSet
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public int Version { get; set; } = 1;
    public bool IsFinal { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public string? CreatedBy { get; set; }
}

/// <summary>项目过程资料（设计图纸/隐蔽工程资料/工作联系函/会议纪要/其他资料），只增不改版。</summary>
public class ProjectDoc
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public string Category { get; set; } = "其他资料";
    public string FileName { get; set; } = "";
    public string StoredPath { get; set; } = "";
    public long SizeBytes { get; set; }
    public string? UploadedBy { get; set; }
    public DateTime UploadedAt { get; set; } = DateTime.Now;
}

/// <summary>GCFX 解析结果（工程信息字符串级提取 + 单位工程构成 JSON + 清单明细 JSON）。金额单位：元。ItemsJson 为逐行提取的清单明细（编码/名称/单位/工程量）；综合单价与合价的二进制字段尚未可靠提取，不在此列。</summary>
public class GcfxParse
{
    public int Id { get; set; }
    public int? ProjectFileId { get; set; }
    public int? ProjectDocId { get; set; }
    public string? ProjectName { get; set; }
    public decimal? TotalAmount { get; set; }
    public string? AmountCn { get; set; }
    public string? Basis { get; set; }
    public string? Region { get; set; }
    public string? UnitsJson { get; set; }
    public string? ItemsJson { get; set; }
    public string? Note { get; set; }
    public DateTime ParsedAt { get; set; } = DateTime.Now;
}

public class ContractFile
{
    public int Id { get; set; }
    public int ContractId { get; set; }
    public string FileName { get; set; } = "";
    public string StoredPath { get; set; } = "";
    public long SizeBytes { get; set; }
    public string? UploadedBy { get; set; }
    public DateTime UploadedAt { get; set; } = DateTime.Now;
}

/// <summary>流程模板定义。Kind=schema：SchemaJson 存放 fields 与 opinions 配置（原有三件套）；
/// Kind=docx：上传 Word 模板，文件与字段配置在 FormTemplateVersion 里带版本保存，CurrentVersionId 指向当前版。</summary>
public class FormTemplate
{
    public int Id { get; set; }
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Code { get; set; } = "";
    public string? Desc { get; set; }
    public string SchemaJson { get; set; } = "{}";
    public int Sort { get; set; }
    public bool IsActive { get; set; } = true;
    /// <summary>schema（内置字段配置）/ docx（上传 Word）/ xlsx（上传 Excel）/ design（在线设计表格模板）。</summary>
    public string Kind { get; set; } = "schema";
    /// <summary>docx/design 模板当前版本 Id（schema 模板为空）。</summary>
    public int? CurrentVersionId { get; set; }
}

/// <summary>Word 流程模板的一个版本：重新上传同模板生成新版本，旧版本保留供旧记录按原版式打开/下载。</summary>
public class FormTemplateVersion
{
    public int Id { get; set; }
    public int TemplateId { get; set; }
    public int Version { get; set; }
    /// <summary>模板 docx 在存储区的落盘全路径。</summary>
    public string StoredPath { get; set; } = "";
    public string? OriginalFileName { get; set; }
    /// <summary>字段配置 JSON：[{name,type,required,options,default,auto,calc}]，type=text/textarea/date/number/select/calc，
    /// auto=user/department/today（自动带入）；calc={kind:sum,fields:[...]} 求和 / {kind:upper,field} 金额大写。</summary>
    public string FieldsJson { get; set; } = "[]";
    /// <summary>解析生成的预览 HTML（占位符为 span.ff[data-f]），上传时生成、随版本保存。</summary>
    public string PreviewHtml { get; set; } = "";
    /// <summary>在线设计版结构 JSON（kind=design 时有值）：标题/列宽/行单元格（标签/字段/签名区）/字号对齐等。</summary>
    public string? DesignJson { get; set; }
    public int? CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>流程表单填写记录。DataJson 为字段值字典。docx 记录绑定模板版本并快照字段配置与预览 HTML，
/// 模板后来改版旧记录仍按旧版式。DepartmentId 为填写人归属部门（数据隔离；存量为空对已挂部门账号可见）。</summary>
public class FormRecord
{
    public int Id { get; set; }
    public int TemplateId { get; set; }
    public string No { get; set; } = "";
    public string DataJson { get; set; } = "{}";
    public string? FilledByName { get; set; }
    public int? CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
    /// <summary>docx 模板版本 Id（schema 记录为空）。</summary>
    public int? TemplateVersionId { get; set; }
    /// <summary>填写时的字段配置快照 JSON（docx 记录）。</summary>
    public string? FieldsSnapshotJson { get; set; }
    /// <summary>填写时的预览 HTML 快照（docx 记录）。</summary>
    public string? PreviewSnapshotHtml { get; set; }
    /// <summary>填写时的在线设计结构快照 JSON（design 记录，模板改版不影响旧记录版式）。</summary>
    public string? DesignSnapshotJson { get; set; }
    /// <summary>归属部门（填写人主部门，数据权限隔离用）。</summary>
    public int? DepartmentId { get; set; }
    /// <summary>草稿 / 已保存。</summary>
    public string Status { get; set; } = "已保存";
}

/// <summary>资料库文档（规章制度/规范文件/标准图集/其他资料）。</summary>
public class LibraryDoc
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Category { get; set; } = "规章制度";
    public string? Format { get; set; }
    /// <summary>置顶（列表排最前）与资料说明（v1.1）。</summary>
    public bool IsPinned { get; set; }
    public string? Description { get; set; }
    public string StoredPath { get; set; } = "";
    public long SizeBytes { get; set; }
    /// <summary>归属部门（数据权限隔离用）：上传时填上传人主部门，存量按上传人回填；为空 = 全员可见（公共资料）。</summary>
    public int? DepartmentId { get; set; }
    public string? UploadedBy { get; set; }
    public DateTime UploadedAt { get; set; } = DateTime.Now;
}

/// <summary>部门（可维护，两级）：ParentId 为空是一级部门（如公司），非空是其下二级部门；最多两级（业务层保证）。
/// 成员与部门多对多（MemberDepartment），每名成员至多一个主部门，成员可挂一级或二级部门。</summary>
public class Department
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>上级部门 Id（一级部门为空）。</summary>
    public int? ParentId { get; set; }
    public int Sort { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>成员-部门关联。IsPrimary 标记主部门（每名成员至多一条为 true，业务层保证）。</summary>
public class MemberDepartment
{
    public int Id { get; set; }
    public int MemberId { get; set; }
    public int DepartmentId { get; set; }
    public bool IsPrimary { get; set; }
}

/// <summary>字典项（业务类型、状态、分类等可维护枚举）。</summary>
public class DictItem
{
    public int Id { get; set; }
    public string Group { get; set; } = "";
    public string Name { get; set; } = "";
    public int Sort { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>投标台账。Status：报名中/编制中/已递交/已开标/已中标/未中标/流标废标。
/// 不存我方报价（用户 2026-12-24 定：容易泄露）。中标后一键生成项目，ProjectId 关联防重复生成。</summary>
public class Bid
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>招标人（甲方）。</summary>
    public string Client { get; set; } = "";
    /// <summary>招标代理。</summary>
    public string? Agency { get; set; }
    public DateTime? Deadline { get; set; }
    public DateTime? OpenDate { get; set; }
    /// <summary>招标限价（元）。</summary>
    public decimal? LimitAmount { get; set; }
    /// <summary>投标保证金（元）。</summary>
    public decimal? Deposit { get; set; }
    /// <summary>中标金额（元，中标后填，生成项目时带过去）。</summary>
    public decimal? WinAmount { get; set; }
    public string Status { get; set; } = "报名中";
    public int? OwnerMemberId { get; set; }
    /// <summary>归属部门（数据权限隔离用）：新建时填创建人主部门，存量按负责人主部门回填；为空 = 全员可见。</summary>
    public int? DepartmentId { get; set; }
    public string? Note { get; set; }
    /// <summary>已生成的项目 Id（中标一键生成后写入）。</summary>
    public int? ProjectId { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}

/// <summary>投标文件。Category：招标文件/商务部分/技术部分。</summary>
public class BidFile
{
    public int Id { get; set; }
    public int BidId { get; set; }
    public string Category { get; set; } = "招标文件";
    public string FileName { get; set; } = "";
    public string StoredPath { get; set; } = "";
    public long SizeBytes { get; set; }
    public string? UploadedBy { get; set; }
    public DateTime UploadedAt { get; set; } = DateTime.Now;
}

/// <summary>角色（权限管理）：预置 6 个（Code 为种子幂等键）+ 可自建。IsSystem 为超级管理员标记（不可删、不可改权限）。</summary>
public class Role
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>预置角色代码（super_admin/sys_admin/dept_leader/member/finance/readonly），自建角色为空。</summary>
    public string? Code { get; set; }
    public bool IsSystem { get; set; }
    /// <summary>数据范围：1=全部，2=本部门及下级，3=本部门（见 DataScopeService）。为空表示尚未设置，种子按预置默认补齐。</summary>
    public int? DataScope { get; set; }
    public int Sort { get; set; }
    public string? Remark { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>角色-权限码关联。Permission 为 Permissions 目录中的权限码。</summary>
public class RolePermission
{
    public int Id { get; set; }
    public int RoleId { get; set; }
    public string Permission { get; set; } = "";
}

/// <summary>用户-角色关联（用户可挂多角色，权限取并集）。</summary>
public class UserRole
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int RoleId { get; set; }
}

/// <summary>
/// 菜单表（仿 EnterpriseMS SysMenu）：Type=目录（分组，无 Path）/ 菜单（对应前端真实路由 Path）。
/// Permission 为关联权限码（多个逗号分隔、任一命中即可见，为空全员可见）；Visible=false 侧栏不显示（菜单管理里可见）。
/// Code 为种子幂等键（系统菜单/目录），IsSystem 的菜单不可删（可隐藏/改名/排序/移组），自建目录为空时可删。
/// Icon 存前端图标注册表键名（web/src/menuIcons.js）。
/// </summary>
public class Menu
{
    public int Id { get; set; }
    public int? ParentId { get; set; }
    public string Name { get; set; } = "";
    public string? Path { get; set; }
    public string? Icon { get; set; }
    public int Sort { get; set; }
    public bool Visible { get; set; } = true;
    public string? Permission { get; set; }
    /// <summary>目录 / 菜单。</summary>
    public string Type { get; set; } = "菜单";
    public string? Code { get; set; }
    public bool IsSystem { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
