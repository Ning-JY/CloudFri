namespace CloudFri.Api.Services;

/// <summary>物理文件存储的统一入口：存储根路径解析与物理文件删除（全站唯一实现，避免各控制器各写一份）。</summary>
public class FileStorage
{
    public string Root { get; }

    public FileStorage(IConfiguration cfg)
        => Root = Path.GetFullPath(cfg["Storage:Root"] ?? "storage");

    /// <summary>删除物理文件（不存在或失败时静默，数据库记录的清理不因物理删除失败而回滚）。</summary>
    public static void TryDeletePhysical(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
