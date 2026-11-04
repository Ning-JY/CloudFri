namespace CloudFri.Api.Services;

/// <summary>物理文件存储的统一入口：存储根路径解析与物理文件删除（全站唯一实现，避免各控制器各写一份）。</summary>
public class FileStorage
{
    public string Root { get; }

    public FileStorage(IConfiguration cfg)
        => Root = Path.GetFullPath(cfg["Storage:Root"] ?? "storage");

    /// <summary>把上传流存入存储区：子目录按段拼接（不存在自动建），文件名为 GUID + 原扩展名，返回落盘全路径。全站唯一落盘实现。</summary>
    public async Task<string> SaveAsync(Stream content, string fileName, params string[] subDirs)
    {
        var dir = Root;
        foreach (var seg in subDirs) dir = Path.Combine(dir, seg);
        Directory.CreateDirectory(dir);
        var stored = Path.Combine(dir, Guid.NewGuid().ToString("N") + Path.GetExtension(fileName));
        using (var fs = File.Create(stored)) await content.CopyToAsync(fs);
        return stored;
    }

    /// <summary>删除物理文件（不存在或失败时静默，数据库记录的清理不因物理删除失败而回滚）。</summary>
    public static void TryDeletePhysical(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
