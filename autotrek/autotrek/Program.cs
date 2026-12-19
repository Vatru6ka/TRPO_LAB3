using System.Reflection;
using autotrek.Data;
using autotrek.Middleware;
using autotrek.Models;
using autotrek.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(opt =>
    opt.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddControllers()
    .ConfigureApiBehaviorOptions(o =>
    {
        // Ошибки разбора JSON и параметров отдаём в формате контракта: { "error": { "code": "VALIDATION_ERROR", ... } }
        o.InvalidModelStateResponseFactory = ctx =>
        {
            var details = ctx.ModelState
                .Where(kv => kv.Value?.Errors.Count > 0)
                .Select(kv => new ErrorDetail(
                    string.IsNullOrEmpty(kv.Key) || kv.Key.StartsWith("$") ? "body" : kv.Key,
                    "Некорректный формат данных"))
                .ToList();
            return new BadRequestObjectResult(new ApiErrorResponse(
                new ApiErrorBody("VALIDATION_ERROR", "Переданные данные не прошли проверку", details)));
        };
    });
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    var xmlFile = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
    if (File.Exists(xmlPath))
        c.IncludeXmlComments(xmlPath);
});

builder.Services.AddHostedService<HourlyTelemetryService>();

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();

app.UseMiddleware<RateLimitMiddleware>();
app.UseMiddleware<ForbiddenMiddleware>();

app.MapControllers();
app.Run();