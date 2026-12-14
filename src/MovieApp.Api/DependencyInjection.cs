using MovieApp.Api.Auth;
using MovieApp.Api.Authentication;
using MovieApp.Api.Observability;
using MovieApp.Api.Cors;
using MovieApp.Api.Errors;
using MovieApp.Api.ForwardedHeaders;
using MovieApp.Api.Identity;
using MovieApp.Api.RateLimiting;
using MovieApp.Api.Swagger;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Configuration;
using MovieApp.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace MovieApp.Api;

public static class DependencyInjection
{
    public static IServiceCollection AddApi(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpContextCurrentUser>();
        services.AddApiExceptionHandling();
        services.AddScoped<WatchHistoryMutationPipelineFilter>();
        services.AddControllers(options =>
        {
            options.Filters.Add<WatchHistoryMutationPipelineFilter>();
            options.Filters.Add<MapExpectedApiExceptionsFilter>();
        });
        services.AddEndpointsApiExplorer();
        services.AddSwaggerWithBearerAuth();
        services.AddJwtAuthentication(configuration);
        services.AddConfiguredForwardedHeaders(configuration);
        services.AddConfiguredCors(configuration);
        services.Configure<WebSessionCookieOptions>(configuration.GetSection(WebSessionCookieOptions.SectionName));
        services.AddSingleton<IWebSessionCookies, WebSessionCookies>();
        services.Configure<SearchRateLimitOptions>(configuration.GetSection(SearchRateLimitOptions.SectionName));
        services.Configure<AccountRateLimitOptions>(configuration.GetSection(AccountRateLimitOptions.SectionName));
        services.Configure<TvShowFollowRateLimitOptions>(
            configuration.GetSection(TvShowFollowRateLimitOptions.SectionName));
        services.Configure<ReviewTranslationRateLimitOptions>(
            configuration.GetSection(ReviewTranslationRateLimitOptions.SectionName));

        services.AddAuthRateLimiting(configuration);

        services.AddOptions<AppOptions>()
            .Bind(configuration.GetSection(AppOptions.SectionName))
            .ValidateOnStart();

        services.AddSingleton<IValidateOptions<AppOptions>, AppOptionsValidator>();

        services.AddOptions<CatalogShareOptions>()
            .Bind(configuration.GetSection(CatalogShareOptions.SectionName))
            .ValidateOnStart();

        services.AddSingleton<IValidateOptions<CatalogShareOptions>, CatalogShareOptionsValidator>();

        services.AddOptions<MobileAppConfigOptions>()
            .Bind(configuration.GetSection(MobileAppConfigOptions.SectionName))
            .ValidateOnStart();

        services.AddSingleton<IValidateOptions<MobileAppConfigOptions>, MobileAppConfigOptionsValidator>();

        services.Configure<DailyGuessOptions>(configuration.GetSection(DailyGuessOptions.SectionName));
        services.Configure<DailyGuessRateLimitOptions>(configuration.GetSection(DailyGuessRateLimitOptions.SectionName));

        return services;
    }
}
