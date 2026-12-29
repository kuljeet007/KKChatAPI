using KKChat_API.Extensions;
using KKChat_API.Hubs;
using KKChat_API.Middleware;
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
    app.MapOpenApi();
    app.MapScalarApiReference(options =>
    {
        options.WithTitle("KKChat API v1")
               .WithTheme(ScalarTheme.Moon);
    });
}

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
