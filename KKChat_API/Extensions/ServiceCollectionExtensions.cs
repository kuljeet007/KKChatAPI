using System.Text;
using System.Threading.RateLimiting;
using FluentValidation;
using KKChat_API.Authentication;
using KKChat_API.Repositories;
using KKChat_API.Security;
using KKChat_API.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.IdentityModel.Tokens;

namespace KKChat_API.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddKKChatOptions(this IServiceCollection services, IConfiguration config)
    {
        services.AddOptions<JwtOptions>()
            .Bind(config.GetSection(JwtOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<StorageOptions>()
            .Bind(config.GetSection(StorageOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<MqttPushOptions>()
            .Bind(config.GetSection(MqttPushOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<WhatsAppOtpOptions>()
            .Bind(config.GetSection(WhatsAppOtpOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        return services;
    }

    public static IServiceCollection AddKKChatDatabase(this IServiceCollection services, IConfiguration config)
    {
        var connStr = config.GetConnectionString("KKChatDb")
            ?? throw new InvalidOperationException("Missing ConnectionStrings:KKChatDb");

        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseSqlServer(connStr));

        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequiredLength = 8;
                options.User.RequireUniqueEmail = false;
            })
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddDefaultTokenProviders();

        services.AddSingleton<ISqlExecutor, SqlExecutor>();
        services.AddScoped<IAuthRepository, AuthRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IChatRepository, ChatRepository>();
        services.AddScoped<IMediaRepository, MediaRepository>();
        services.AddScoped<IGroupFeaturesRepository, GroupFeaturesRepository>();
        services.AddScoped<IE2EERepository, E2EERepository>();
        services.AddScoped<ICallRepository, CallRepository>();
        services.AddScoped<IPushRepository, PushRepository>();
        services.AddSingleton<ISealedSenderService, SealedSenderService>();
        services.AddSingleton<ITurnCredentialsService, TurnCredentialsService>();
        services.AddHostedService<KKPushDispatcherService>();
        services.AddHostedService<CleanupBackgroundWorker>();
        services.AddHostedService<ScheduledMessageDispatcher>();
        services.AddSingleton<IImageProcessingService, ImageProcessingService>();
        services.AddHttpClient<ILinkPreviewService, LinkPreviewService>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(6);
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AllowAutoRedirect = false // Prevent SSRF redirect bypasses to private IPs!
        });
        services.AddSingleton<IPresenceService, PresenceService>();
        services.AddSingleton<IBackgroundEventQueue, BackgroundEventQueue>();
        services.AddHostedService<BackgroundEventWorker>();
        services.AddSingleton<IJwtTokenService, JwtTokenService>();
        services.AddSingleton<IStorageService, LocalStorageService>();
        services.AddHttpClient<IWhatsAppOtpService, MsgClubWhatsAppOtpService>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
        });
        return services;
    }

    public static IServiceCollection AddKKChatAuth(this IServiceCollection services, IConfiguration config)
    {
        var jwt = config.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
            ?? throw new InvalidOperationException("Missing JWT configuration section.");

        var keyBytes = Encoding.UTF8.GetBytes(jwt.SigningKey);

        services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
            })
            .AddJwtBearer(options =>
            {
                options.SaveToken = false;
                options.RequireHttpsMetadata = false; // Enforce TLS at reverse proxy / prod config
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = jwt.Issuer,
                    ValidAudience = jwt.Audience,
                    IssuerSigningKey = new SymmetricSecurityKey(keyBytes),
                    ClockSkew = TimeSpan.FromSeconds(30)
                };

                // Allow SignalR WebSockets to pass JWT via ?access_token=...
                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        var accessToken = context.Request.Query["access_token"];
                        var path = context.HttpContext.Request.Path;
                        if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs"))
                        {
                            context.Token = accessToken;
                        }
                        return Task.CompletedTask;
                    }
                };
            });

        services.AddAuthorization();
        return services;
    }

    public static IServiceCollection AddKKChatSignalR(this IServiceCollection services)
    {
        services.AddSignalR(options =>
            {
                options.EnableDetailedErrors = false;
                options.KeepAliveInterval = TimeSpan.FromSeconds(15);
                options.ClientTimeoutInterval = TimeSpan.FromSeconds(45);
                options.MaximumReceiveMessageSize = 64 * 1024;
            })
            .AddMessagePackProtocol();

        return services;
    }

    public static IServiceCollection AddKKChatSecurityAndPerf(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddValidatorsFromAssemblyContaining<Program>();

        services.AddHybridCache(options =>
        {
            options.DefaultEntryOptions = new HybridCacheEntryOptions
            {
                Expiration = TimeSpan.FromMinutes(10),
                LocalCacheExpiration = TimeSpan.FromMinutes(2)
            };
        });

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.AddFixedWindowLimiter("otp", opt =>
            {
                opt.PermitLimit = 5;
                opt.Window = TimeSpan.FromMinutes(1);
                opt.QueueLimit = 0;
            });

            options.AddSlidingWindowLimiter("api", opt =>
            {
                opt.PermitLimit = 120;
                opt.Window = TimeSpan.FromMinutes(1);
                opt.SegmentsPerWindow = 6;
                opt.QueueLimit = 0;
            });
        });

        services.AddCors(options =>
        {
            options.AddPolicy("KKChatCors", policy =>
                policy.SetIsOriginAllowed(_ => true)
                      .AllowAnyHeader()
                      .AllowAnyMethod()
                      .AllowCredentials());
        });

        services.AddResponseCompression(options =>
        {
            options.EnableForHttps = true;
        });

        return services;
    }
}
