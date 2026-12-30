using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CloudFri.Api.Data;

/// <summary>仅供 dotnet-ef 设计时生成迁移用（不连真实库）；运行时仍走 Program.cs 的配置。</summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var opt = new DbContextOptionsBuilder<AppDbContext>()
            .UseMySql("server=localhost;port=3306;database=cloudfri;user=root;password=cloudfri",
                new MySqlServerVersion(new Version(8, 0, 36)))
            .Options;
        return new AppDbContext(opt);
    }
}
