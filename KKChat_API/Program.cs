using KKChat_API.Database;
using KKChat_API.Extensions;
using KKChat_API.Hubs;
using KKChat_API.Middleware;
using Microsoft.Extensions.FileProviders;
using Scalar.AspNetCore;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((ctx, lc) => lc
    .ReadFrom.Configuration(ctx.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console());

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services
    .AddKKChatOptions(builder.Configuration)
    .AddKKChatDatabase(builder.Configuration)
    .AddKKChatAuth(builder.Configuration)
    .AddKKChatSignalR()
    .AddKKChatSecurityAndPerf();

builder.Services.AddControllers();
builder.Services.AddOpenApi("v1");
builder.Services.AddHealthChecks();

var app = builder.Build();

app.UseExceptionHandler();
app.UseSerilogRequestLogging();
app.UseResponseCompression();

if (app.Environment.IsDevelopment())
{
    await DbInitializer.InitializeAsync(app.Configuration, app.Logger);
    app.MapOpenApi();
    app.MapScalarApiReference(options =>
    {
        options.WithTitle("KKChat API v1")
               .WithTheme(ScalarTheme.Moon);
    });

    // Friendly redirects so hitting / or old /swagger opens Scalar API docs immediately
    app.MapGet("/", () => Results.Redirect("/scalar/v1")).ExcludeFromDescription();
    app.MapGet("/swagger", () => Results.Redirect("/scalar/v1")).ExcludeFromDescription();
    app.MapGet("/swagger/index.html", () => Results.Redirect("/scalar/v1")).ExcludeFromDescription();
}
else
{
    app.MapGet("/", () => Results.Ok(new { app = "KKChat API", status = "running" })).ExcludeFromDescription();
}

var mediaRoot = Path.GetFullPath(app.Configuration["Storage:LocalRootPath"] ?? "ChatMedia");
Directory.CreateDirectory(mediaRoot);
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(mediaRoot),
    RequestPath = "/ChatMedia"
});

app.UseCors("KKChatCors");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health/live");
app.MapControllers();
app.MapHub<ChatHub>("/hubs/chatHub");
app.MapHub<CallHub>("/hubs/callHub");

app.Run();

// Expose Program class for WebApplicationFactory integration tests
public partial class Program;
