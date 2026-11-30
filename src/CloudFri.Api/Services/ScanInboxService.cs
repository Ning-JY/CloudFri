using CloudFri.Api.Data;
using CloudFri.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace CloudFri.Api.Services;

/// <summary>扫描收件箱：监视服务器上的收件箱目录（扫描仪“扫描到文件夹”的落点）。
/// 新文件写完（大小两轮检查不变）后，自动走资料库同一条落盘管线（LibraryService → FileStorage）
/// 导入，分类固定为“扫描收件箱”、上传人记“扫描仪”，导入成功后删除收件箱原件；
/// 连续失败 3 次的文件移入 _failed 子目录等待人工处理，不再反复重试。</summary>
public class ScanInboxService : BackgroundService
{
    public const string CategoryName = "扫描收件箱";

    private static readonly HashSet<string> Exts = new(StringComparer.OrdinalIgnoreCase)
        { ".pdf", ".jpg", ".jpeg", ".png", ".tif", ".tiff", ".bmp", ".webp" };

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<ScanInboxService> _log;
    private readonly string _inbox;
    private readonly int _intervalSec;
    private readonly Dictionary<string, (long Size, DateTime Mtime)> _seen = new();
    private readonly Dictionary<string, int> _fails = new();

    public ScanInboxService(IServiceScopeFactory scopes, FileStorage storage, IConfiguration cfg, ILogger<ScanInboxService> log)
    {
        _scopes = scopes;
        _log = log;
        var configured = cfg["Scan:InboxPath"];
        _inbox = string.IsNullOrWhiteSpace(configured)
            ? Path.GetFullPath(Path.Combine(storage.Root, "..", "scan-inbox"))
            : configured;
        _intervalSec = Math.Clamp(cfg.GetValue("Scan:IntervalSeconds", 10), 3, 300);
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try { Directory.CreateDirectory(_inbox); }
        catch (Exception ex) { _log.LogError(ex, "扫描收件箱目录创建失败：{Inbox}", _inbox); }
        _log.LogInformation("扫描收件箱已启动：{Inbox}（每 {Sec} 秒检查一次）", _inbox, _intervalSec);
        await EnsureCategoryAsync(ct);
        while (!ct.IsCancellationRequested)
        {
            try { await ScanOnceAsync(ct); }
            catch (Exception ex) { _log.LogError(ex, "扫描收件箱检查失败"); }
            try { await Task.Delay(TimeSpan.FromSeconds(_intervalSec), ct); }
            catch (TaskCanceledException) { break; }
        }
    }

    /// <summary>保证资料库分类字典里有“扫描收件箱”（存量库种子不会重跑，在此幂等补齐，前端分类页签才有入口）。</summary>
    private async Task EnsureCategoryAsync(CancellationToken ct)
    {
        try
        {
            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            if (!await db.DictItems.AnyAsync(x => x.Group == "LibCategory" && x.Name == CategoryName, ct))
            {
                var maxSort = await db.DictItems.Where(x => x.Group == "LibCategory").MaxAsync(x => (int?)x.Sort, ct) ?? 0;
                db.DictItems.Add(new DictItem { Group = "LibCategory", Name = CategoryName, Sort = maxSort + 1 });
                await db.SaveChangesAsync(ct);
                _log.LogInformation("已补建资料库分类：{Category}", CategoryName);
            }
        }
        catch (Exception ex) { _log.LogError(ex, "补建扫描收件箱分类失败（下一轮启动不再重试，不影响导入，文件分类仍会写入）"); }
    }

    private async Task ScanOnceAsync(CancellationToken ct)
    {
        if (!Directory.Exists(_inbox)) return;
        var present = new HashSet<string>();
        foreach (var path in Directory.EnumerateFiles(_inbox))
        {
            var name = Path.GetFileName(path);
            if (name.StartsWith('.') || name.StartsWith('_')) continue;
            if (!Exts.Contains(Path.GetExtension(name))) continue;
            present.Add(path);
            var fi = new FileInfo(path);
            if (!fi.Exists) continue;
            // 稳定性判定：本轮只登记（大小/修改时间），与上一轮完全一致才导入，避免读到扫描仪写一半的文件
            if (!_seen.TryGetValue(path, out var prev) || prev.Size != fi.Length || prev.Mtime != fi.LastWriteTime)
            {
                _seen[path] = (fi.Length, fi.LastWriteTime);
                continue;
            }
            await ImportAsync(path, fi.Length, ct);
        }
        // 清理已消失文件的跟踪记录
        foreach (var gone in _seen.Keys.Where(k => !present.Contains(k)).ToList()) { _seen.Remove(gone); _fails.Remove(gone); }
    }

    private async Task ImportAsync(string path, long size, CancellationToken ct)
    {
        var name = Path.GetFileName(path);
        try
        {
            long docId;
            // 关键：FileStream 必须用独立作用域包住，确保删除原文件前流已释放，
            // 否则 Windows 下 File.Delete 会抛 IOException（文件被占用），导致反复重试、重复导入。
            using (var scope = _scopes.CreateScope())
            {
                var lib = scope.ServiceProvider.GetRequiredService<LibraryService>();
                await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                var doc = await lib.UploadAsync(CategoryName, null, name, fs, size, "扫描仪");
                docId = doc.Id;
            }
            File.Delete(path);
            _seen.Remove(path); _fails.Remove(path);
            _log.LogInformation("扫描收件箱导入成功：{Name} → 资料库 #{Id}", name, docId);
        }
        catch (Exception ex)
        {
            var n = _fails[path] = _fails.GetValueOrDefault(path) + 1;
            _log.LogError(ex, "扫描收件箱导入失败（第 {N} 次）：{Name}", n, name);
            if (n >= 3)
            {
                try
                {
                    var failedDir = Path.Combine(_inbox, "_failed");
                    Directory.CreateDirectory(failedDir);
                    File.Move(path, Path.Combine(failedDir, name), overwrite: true);
                    _seen.Remove(path); _fails.Remove(path);
                    _log.LogWarning("扫描文件已移入 _failed 待人工处理：{Name}", name);
                }
                catch (Exception moveEx) { _log.LogError(moveEx, "移入 _failed 失败：{Name}", name); }
            }
        }
    }
}
