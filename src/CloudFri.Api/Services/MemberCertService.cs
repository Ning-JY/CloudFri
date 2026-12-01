using CloudFri.Api.Data;
using CloudFri.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace CloudFri.Api.Services;

/// <summary>成员证件档案业务：一份证件一条记录（类别/名称/编号/发证与到期日期）+ 一份扫描件，
/// 文件走 FileStorage 统一落盘、重传替换（与发票文件同一套路）。到期口径：已过期 = 到期日 < 今天；
/// 临期 = 今天起 90 天内到期。</summary>
public class MemberCertService
{
    private readonly AppDbContext _db;
    private readonly FileStorage _storage;
    public MemberCertService(AppDbContext db, FileStorage storage) { _db = db; _storage = storage; }

    public const int ExpiringDays = 90;

    public record CertReq(string Category, string Name, string? CertNo, DateOnly? IssueDate, DateOnly? ExpiryDate, string? Remark);

    private static object Shape(MemberCert c) => new
    {
        c.Id, c.MemberId, c.Category, c.Name, c.CertNo, c.IssueDate, c.ExpiryDate, c.Remark,
        c.FileName, c.SizeBytes, c.UploadedBy, c.CreatedAt
    };

    /// <summary>某成员的证件列表：先按到期日近远排（长期有效排最后），同到期日按 Id。</summary>
    public async Task<List<object>> ListAsync(int memberId)
    {
        var rows = await _db.MemberCerts.Where(x => x.MemberId == memberId)
            .OrderBy(x => x.ExpiryDate == null).ThenBy(x => x.ExpiryDate).ThenBy(x => x.Id)
            .ToListAsync();
        return rows.Select(Shape).ToList();
    }

    /// <summary>全员证件汇总（成员名单上的证件数/到期角标用）：每人一条计数。</summary>
    public async Task<List<object>> SummaryAsync()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var limit = today.AddDays(ExpiringDays);
        var rows = await _db.MemberCerts
            .GroupBy(x => x.MemberId)
            .Select(g => new
            {
                MemberId = g.Key,
                Total = g.Count(),
                Expired = g.Count(x => x.ExpiryDate != null && x.ExpiryDate < today),
                Expiring = g.Count(x => x.ExpiryDate != null && x.ExpiryDate >= today && x.ExpiryDate <= limit)
            })
            .ToListAsync();
        return rows.Cast<object>().ToList();
    }

    /// <summary>新增证件：成员不存在返回 (null, null)，名称/类别为空返回错误信息。</summary>
    public async Task<(MemberCert? Cert, string? Error)> CreateAsync(int memberId, CertReq req)
    {
        if (!await _db.Members.AnyAsync(x => x.Id == memberId)) return (null, null);
        if (string.IsNullOrWhiteSpace(req.Name)) return (null, "请填写证件名称");
        if (string.IsNullOrWhiteSpace(req.Category)) return (null, "请选择证件类别");
        var c = new MemberCert
        {
            MemberId = memberId, Category = req.Category.Trim(), Name = req.Name.Trim(),
            CertNo = req.CertNo, IssueDate = req.IssueDate, ExpiryDate = req.ExpiryDate, Remark = req.Remark
        };
        _db.MemberCerts.Add(c);
        await _db.SaveChangesAsync();
        return (c, null);
    }

    /// <summary>编辑证件元数据（文件不动）：不存在返回 (null, null)。</summary>
    public async Task<(MemberCert? Cert, string? Error)> UpdateAsync(int memberId, int certId, CertReq req)
    {
        var c = await _db.MemberCerts.FirstOrDefaultAsync(x => x.Id == certId && x.MemberId == memberId);
        if (c == null) return (null, null);
        if (string.IsNullOrWhiteSpace(req.Name)) return (null, "请填写证件名称");
        if (string.IsNullOrWhiteSpace(req.Category)) return (null, "请选择证件类别");
        c.Category = req.Category.Trim();
        c.Name = req.Name.Trim();
        c.CertNo = req.CertNo;
        c.IssueDate = req.IssueDate;
        c.ExpiryDate = req.ExpiryDate;
        c.Remark = req.Remark;
        await _db.SaveChangesAsync();
        return (c, null);
    }

    /// <summary>删除证件（连带物理文件）：不存在返回 null。</summary>
    public async Task<MemberCert?> DeleteAsync(int memberId, int certId)
    {
        var c = await _db.MemberCerts.FirstOrDefaultAsync(x => x.Id == certId && x.MemberId == memberId);
        if (c == null) return null;
        var path = c.StoredPath;
        _db.MemberCerts.Remove(c);
        await _db.SaveChangesAsync();
        if (path != null) FileStorage.TryDeletePhysical(path);
        return c;
    }

    // ---------- 扫描件文件（一份证件一份，重传替换） ----------

    /// <summary>上传/替换扫描件：证件不存在返回 null。</summary>
    public async Task<MemberCert?> SaveFileAsync(int memberId, int certId, string fileName, Stream content, long size, string userName)
    {
        var c = await _db.MemberCerts.FirstOrDefaultAsync(x => x.Id == certId && x.MemberId == memberId);
        if (c == null) return null;
        var oldPath = c.StoredPath;
        var stored = await _storage.SaveAsync(content, fileName, "members", memberId.ToString(), "certs");
        c.FileName = fileName;
        c.StoredPath = stored;
        c.SizeBytes = size;
        c.UploadedBy = userName;
        await _db.SaveChangesAsync();
        if (oldPath != null && oldPath != stored) FileStorage.TryDeletePhysical(oldPath);
        return c;
    }

    /// <summary>取证件（供下载）：无记录或未上传扫描件返回 null。</summary>
    public async Task<MemberCert?> GetFileAsync(int memberId, int certId)
    {
        var c = await _db.MemberCerts.FirstOrDefaultAsync(x => x.Id == certId && x.MemberId == memberId);
        return c?.StoredPath != null ? c : null;
    }

    /// <summary>删除扫描件（记录保留、清空文件字段）：不存在返回 null。</summary>
    public async Task<MemberCert?> DeleteFileAsync(int memberId, int certId)
    {
        var c = await _db.MemberCerts.FirstOrDefaultAsync(x => x.Id == certId && x.MemberId == memberId);
        if (c == null) return null;
        var oldPath = c.StoredPath;
        c.FileName = null;
        c.StoredPath = null;
        c.SizeBytes = null;
        await _db.SaveChangesAsync();
        if (oldPath != null) FileStorage.TryDeletePhysical(oldPath);
        return c;
    }
}
