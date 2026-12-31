using System.Linq.Expressions;
using GameFrameX.Client.Api.GameAccount.Dto;
using GameFrameX.Core.Localization.Errors;

namespace GameFrameX.Client.Api.GameAccount;

public partial class GameAccountController
{
    private async Task<HttpJsonResultData<GameAccountDetailResponse>> BindAsync(
        Expression<Func<GameUserEntity, bool>> matches, Action<GameUserEntity> bind,
        Expression<Func<GameUserEntity, object>> columns, AccountErrorCode conflict)
    {
        var userId = CurrentPlayer.UserId;
        var account = await PRepository.GetFirstAsync(user => user.Id == userId);
        if (account == null)
        {
            return BindingError(AccountErrorCode.AccountNotFound);
        }
        if (await PRepository.AsQueryable().Where(matches).AnyAsync(user => user.Id != userId))
        {
            return BindingError(conflict);
        }

        bind(account);
        var affected = await PRepository.UpdateColumnsWithOptimisticLockAsync(account, columns);
        return BindingResult(account, affected);
    }

    /// <summary>按客户端协议指定的渠道解除当前玩家的绑定。</summary>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameAccountDetailResponse))]
    public Task<HttpJsonResultData<GameAccountDetailResponse>> Unbind([FromBody] GameAccountUnbindRequest input)
    {
        return input.Type switch
        {
            "google" => UnbindGoogleAsync(null),
            "apple" => UnbindAppleAsync(null),
            "facebook" => UnbindFacebookAsync(null, AccountErrorCode.AccountNoBindFacebookId),
            "wechat" => UnbindWeChatAsync(null),
            "qq" => UnbindQQAsync(null),
            "twitter" => UnbindAsync(account => account.TwitterId, account => account.TwitterId = null, AccountErrorCode.AccountNoBindTwitterId),
            "discord" => UnbindAsync(account => account.DiscordId, account => account.DiscordId = null, AccountErrorCode.AccountNoBindDiscordId),
            "phone" => UnbindAsync(account => account.Phone, account => account.Phone = null, AccountErrorCode.AccountNoBindPhone),
            "email" => UnbindAsync(account => account.Email, account =>
            {
                account.Email = null;
                account.EmailPassword = null;
            }, AccountErrorCode.AccountNoBindEmail),
            _ => Task.FromResult(BindingError(AccountErrorCode.AccountUnBindNotFound))
        };
    }

    private async Task<HttpJsonResultData<GameAccountDetailResponse>> UnbindAsync(
        Func<GameUserEntity, string?> binding, Action<GameUserEntity> clear, AccountErrorCode missing,
        string? password = null, Func<GameUserEntity, string>? passwordHash = null)
    {
        var userId = CurrentPlayer.UserId;
        var account = await PRepository.GetFirstAsync(user => user.Id == userId);
        if (account == null)
        {
            return BindingError(AccountErrorCode.AccountNotFound);
        }
        if (string.IsNullOrEmpty(binding(account)))
        {
            return BindingError(missing);
        }
        if (!string.IsNullOrEmpty(password) &&
            (passwordHash == null || !_gameUserPasswordService.Verify(password, passwordHash(account))))
        {
            return BindingError(AccountErrorCode.AccountOrPasswordError);
        }

        // 绑定列在数据库中允许为空，解绑时必须显式写入 NULL。
        clear(account);
        var affected = await PRepository.Context.UpdateWithOptimisticLockAsync(account, ignoreAllNullColumns: false);
        return BindingResult(account, affected);
    }

    private static HttpJsonResultData<GameAccountDetailResponse> BindingError(AccountErrorCode error)
    {
        return HttpJsonResultData<GameAccountDetailResponse>.Error((int)error, ErrorLocalizer.Localize(error));
    }

    private static HttpJsonResultData<GameAccountDetailResponse> BindingResult(GameUserEntity account, int affected)
    {
        if (affected <= 0)
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)SystemErrorCode.InnerError, ErrorLocalizer.Localize(SystemErrorCode.InnerError));
        }

        var output = account.Adapt<GameAccountDetailResponse>();
        output.CreatedTime = account.CreatedTime;
        output.IsGuest = IsGuest(account);
        return HttpJsonResultData<GameAccountDetailResponse>.Success(output);
    }
}
