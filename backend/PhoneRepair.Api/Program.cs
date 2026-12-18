using PhoneRepair.Api.Data;
using PhoneRepair.Api.Services;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://localhost:5080");
builder.Services.AddControllers();
builder.Services.AddSingleton<SqlHelper>();
builder.Services.AddScoped<AccountingService>();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins("http://localhost").AllowAnyHeader().AllowAnyMethod()));
var app = builder.Build();

app.UseCors();

// تحويل أخطاء قواعد العمل وأخطاء SQL إلى ردود نصية مفهومة للواجهة
app.Use(async (ctx, next) =>
{
    try { await next(); }
    catch (BusinessException ex) { await Fail(ctx, ex.Status, ex.Message); }
    catch (SqlHelperException ex)
    {
        var status = ex.Number is 547 or 2601 or 2627 ? 400 : 500;
        await Fail(ctx, status, ex.Message);
    }
});

// مفتاح بسيط للـ API (ليس نظام مستخدمين). اتركه فارغاً في appsettings لتعطيله.
var apiKey = app.Configuration["ApiKey"];
app.Use(async (ctx, next) =>
{
    if (!string.IsNullOrEmpty(apiKey) && ctx.Request.Path.StartsWithSegments("/api")
        && !HttpMethods.IsOptions(ctx.Request.Method) && ctx.Request.Headers["X-Api-Key"] != apiKey)
    {
        await Fail(ctx, 401, "مفتاح الـ API غير صحيح");
        return;
    }
    await next();
});

app.MapGet("/health", () => Results.Ok(new { status = "ok", app = "PhoneRepair.Api" }));
// قائمة بكل مسارات الـ API (بديل Swagger)
app.MapGet("/api", (EndpointDataSource eds) => Results.Ok(
    eds.Endpoints.OfType<RouteEndpoint>()
       .Where(e => e.RoutePattern.RawText?.StartsWith("api/") == true)
       .Select(e => new
       {
           route = "/" + e.RoutePattern.RawText,
           methods = e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods
       })
       .OrderBy(x => x.route)));
app.MapControllers();

// فحص مبكر للاتصال والجداول حتى تظهر المشكلة عند التشغيل لا عند أول طلب
try
{
    var n = app.Services.GetRequiredService<SqlHelper>().Scalar<int>("SELECT COUNT(*) AS N FROM Accounts");
    app.Logger.LogInformation("تم الاتصال بقاعدة البيانات. عدد الحسابات: {N}", n);
}
catch (Exception ex)
{
    app.Logger.LogError("تعذر الاتصال بقاعدة البيانات أو الجداول غير موجودة (نفّذ سكربتات database/ أولاً): {Message}", ex.Message);
}

app.Run();

static async Task Fail(HttpContext ctx, int status, string message)
{
    if (ctx.Response.HasStarted) return;
    ctx.Response.StatusCode = status;
    ctx.Response.ContentType = "text/plain; charset=utf-8";
    await ctx.Response.WriteAsync(message);
}
