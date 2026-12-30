using System.Text;
using CloudFri.Api.Data;
using CloudFri.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

var conn = builder.Configuration.GetConnectionString("Default")
    ?? "server=localhost;port=3306;database=cloudfri;user=root;password=cloudfri;TreatTinyAsBoolean=true";
builder.Services.AddDbContext<AppDbContext>(opt =>
    opt.UseMySql(conn, new MySqlServerVersion(new Version(8, 0, 36))));

var jwtKey = builder.Configuration["Jwt:Key"] ?? "dev-only-key-change-in-production-0123456789abcdef";
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(opt =>
    {
        opt.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"] ?? "CloudFri",
            ValidAudience = builder.Configuration["Jwt:Audience"] ?? "CloudFri",
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))
        };
    });
builder.Services.AddAuthorization();

builder.Services.AddScoped<FormService>();
builder.Services.AddScoped<StatsService>();
builder.Services.AddScoped<MemberService>();
builder.Services.AddScoped<MemberCertService>();
builder.Services.AddScoped<DepartmentService>();
builder.Services.AddScoped<DictService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<PermissionService>();
builder.Services.AddScoped<DataScopeService>();
builder.Services.AddScoped<MenuService>();
builder.Services.AddScoped<RoleService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddSingleton<FileStorage>();
builder.Services.AddScoped<ProjectService>();
builder.Services.AddScoped<ReceiptService>();
builder.Services.AddScoped<ContractService>();
builder.Services.AddScoped<FeeService>();
builder.Services.AddScoped<ProjectFileService>();
builder.Services.AddScoped<LibraryService>();
builder.Services.AddScoped<BidService>();
builder.Services.AddHostedService<ScanInboxService>();

// multipart 表单解析上限：默认仅 128MB，与上传接口的 RequestSizeLimit(300/500MB) 不匹配，
// 大文件上传会在模型绑定阶段直接返回 400（Multipart body length limit exceeded）。
builder.Services.Configure<FormOptions>(o =>
{
    o.MultipartBodyLengthLimit = 524288000;  // 500 MB，与最大 RequestSizeLimit 对齐
    o.MemoryBufferThreshold = 52428800;      // 50 MB，超过部分落磁盘，避免大文件全量占用内存
});
builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddCors(opt => opt.AddPolicy("dev", p => p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseCors("dev");
    app.MapOpenApi();
}

app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "ok", time = DateTime.Now }));
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapFallbackToFile("index.html");

// 建库 + 种子（管理员、成员名单、字典、流程模板）
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    // 数据库可能尚未完全就绪（MySQL 首次初始化有窗口期），带间隔重试，避免 EF 内部 Exists 紧密重试空转
    for (var attempt = 1; ; attempt++)
    {
        try
        {
            db.Database.Migrate();
            await SeedData.RunAsync(db, builder.Configuration);
            break;
        }
        catch (Exception ex) when (attempt < 15)
        {
            Console.WriteLine($"[startup] 数据库未就绪（第 {attempt} 次）：{ex.Message}，5 秒后重试");
            Thread.Sleep(5000);
        }
    }
}

app.Run();
