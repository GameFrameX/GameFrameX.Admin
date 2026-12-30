using GameFrameX.Foundation.Json;
using GameFrameX.Core.Service.Cache;
using GameFrameX.Entity.System;
using Lazy.Captcha.Core.Generator;

namespace GameFrameX.Core.Service.PlatformCaptcha;

/// <summary>
/// 平台图形验证码运行时配置提供器。
/// </summary>
public sealed class PlatformCaptchaConfigProvider : IPlatformCaptchaConfigProvider
{
    private const string CacheKey = PlatformCaptchaConfigConstants.ConfigCode + ":runtime";
    private readonly SqlSugarRepository<SystemConfigEntity> _systemConfigRepository;
    private readonly SystemCacheService _systemCacheService;

    public PlatformCaptchaConfigProvider(SqlSugarRepository<SystemConfigEntity> systemConfigRepository, SystemCacheService systemCacheService)
    {
        _systemConfigRepository = systemConfigRepository;
        _systemCacheService = systemCacheService;
    }

    /// <summary>
    /// 获取当前平台验证码配置。缺失或格式无效时拒绝继续使用验证码链路。
    /// </summary>
    public async Task<PlatformCaptchaSettings> GetRequiredSettingsAsync()
    {
        var cached = _systemCacheService.Get<PlatformCaptchaSettings>(CacheKey);
        if (cached != null)
        {
            return cached;
        }

        var config = await _systemConfigRepository.GetFirstAsync(u => u.Code == PlatformCaptchaConfigConstants.ConfigCode);
        return CacheRequiredSettings(config);
    }

    /// <summary>
    /// 同步获取当前平台验证码配置（缓存优先；缓存缺失时走 SqlSugar 同步读取）。
    /// 供同步 <c>ICaptcha</c> 实现使用，避免在同步调用栈上 <c>.GetAwaiter().GetResult()</c> 阻塞。
    /// </summary>
    public PlatformCaptchaSettings GetRequiredSettings()
    {
        var cached = _systemCacheService.Get<PlatformCaptchaSettings>(CacheKey);
        if (cached != null)
        {
            return cached;
        }

        var config = _systemConfigRepository.GetFirst(u => u.Code == PlatformCaptchaConfigConstants.ConfigCode);
        return CacheRequiredSettings(config);
    }

    /// <summary>
    /// 校验、缓存并返回平台验证码配置；配置缺失或格式无效时抛业务异常。
    /// </summary>
    private PlatformCaptchaSettings CacheRequiredSettings(SystemConfigEntity config)
    {
        if (config == null || string.IsNullOrWhiteSpace(config.Value))
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.CaptchaMissing).StatusCode(500);
        }

        var settings = Deserialize(config.Value);
        Validate(settings);
        _systemCacheService.Set(CacheKey, settings);
        return settings;
    }

    /// <summary>
    /// 删除当前 Host 内的验证码配置缓存。
    /// </summary>
    public void Invalidate()
    {
        _systemCacheService.Remove(CacheKey);
    }

    /// <summary>
    /// 反序列化平台验证码配置。
    /// </summary>
    public static PlatformCaptchaSettings Deserialize(string value)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(value);
            return JsonHelper.DeserializeFromUtf8Bytes<PlatformCaptchaSettings>(System.Text.Encoding.UTF8.GetBytes(value), JsonSerializerOptions.Web) ?? throw new JsonException();
        }
        catch (JsonException)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.CaptchaInvalid).StatusCode(500);
        }
    }

    /// <summary>
    /// 序列化并校验长度。
    /// </summary>
    public static string Serialize(PlatformCaptchaSettings settings)
    {
        Validate(settings);
        var value = JsonHelper.Serialize(settings, JsonSerializerOptions.Web);
        if (value.Length > PlatformCaptchaConfigConstants.MaxSerializedLength)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.CaptchaTooLong);
        }

        return value;
    }

    /// <summary>
    /// 校验平台验证码配置。
    /// </summary>
    public static void Validate(PlatformCaptchaSettings settings)
    {
        if (settings == null)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.CaptchaRequired).StatusCode(500);
        }

        if (!global::System.Enum.IsDefined(typeof(CaptchaType), settings.CaptchaType))
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.CaptchaTypeInvalid).StatusCode(500);
        }

        if (settings.Version <= 0)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.CaptchaVersionInvalid).StatusCode(500);
        }

        if (settings.CodeLength <= 0 || settings.CodeLength > 8)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.CaptchaLengthInvalid).StatusCode(500);
        }

        if (settings.ExpirySeconds < 10 || settings.ExpirySeconds > 600)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.CaptchaLifetimeInvalid).StatusCode(500);
        }

        ValidateImage(settings.ImageOption);
    }

    private static void ValidateImage(PlatformCaptchaImageSettings image)
    {
        if (image == null)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.CaptchaImageRequired).StatusCode(500);
        }

        if (image.Width < 80 || image.Width > 400 || image.Height < 30 || image.Height > 180)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.CaptchaDimensionsInvalid).StatusCode(500);
        }

        if (image.FontSize < 12 || image.FontSize > 96)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.CaptchaFontSizeInvalid).StatusCode(500);
        }

        if (image.BubbleMinRadius < 0 || image.BubbleMaxRadius < 0 || image.BubbleMinRadius > image.BubbleMaxRadius)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.CaptchaRadiusInvalid).StatusCode(500);
        }

        if (image.BubbleCount < 0 || image.BubbleCount > 30 || image.InterferenceLineCount < 0 || image.InterferenceLineCount > 30)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.CaptchaNoiseInvalid).StatusCode(500);
        }

        if (image.BubbleThickness < 0 || image.BubbleThickness > 10)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.CaptchaThicknessInvalid).StatusCode(500);
        }

        if (image.FrameDelay < 50 || image.FrameDelay > 2000 || image.Quality < 1 || image.Quality > 100)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.CaptchaAnimationInvalid).StatusCode(500);
        }

        if (string.IsNullOrWhiteSpace(image.FontFamily) || image.FontFamily.Length > 32)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.CaptchaFontInvalid).StatusCode(500);
        }

        ValidateColor(image.BackgroundColor, true);
        foreach (var color in SplitColors(image.ForegroundColors))
        {
            ValidateColor(color, false);
        }
    }

    internal static string[] SplitColors(string colors)
    {
        return string.IsNullOrWhiteSpace(colors)
                   ? Array.Empty<string>()
                   : colors.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static void ValidateColor(string color, bool required)
    {
        if (string.IsNullOrWhiteSpace(color))
        {
            if (required)
            {
                throw BusinessError.Oh(PlatformConfigErrorCode.CaptchaColorRequired).StatusCode(500);
            }

            return;
        }

        if (!Regex.IsMatch(color, "^#?([0-9a-fA-F]{3,4}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$"))
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.CaptchaColorInvalid).StatusCode(500);
        }
    }
}