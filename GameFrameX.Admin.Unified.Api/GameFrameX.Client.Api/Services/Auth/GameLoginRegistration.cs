namespace GameFrameX.Client.Api.Services.Auth;

public static class GameLoginRegistration
{
    public static IServiceCollection AddGameLoginProviders(this IServiceCollection services)
    {
        services.AddScoped<IGameLoginProvider, DeviceLoginProvider>();
        services.AddScoped<IGameLoginProvider, WeChatMiniGameLoginProvider>();
        services.AddScoped<IGameLoginProvider, SessionLoginProvider>();
        services.AddScoped<IGameLoginProvider, PasswordLoginProvider>();
        services.AddScoped<IGameLoginProvider, BindingLoginProvider>();
        return services;
    }
}
