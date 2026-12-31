using GameFrameX.Client.Api.GameAccount.Dto;

namespace GameFrameX.Client.Api.GameAccount;

public partial class GameAccountController
{
    /// <summary>
    /// 绑定Facebook账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameAccountDetailResponse))]
    public Task<HttpJsonResultData<GameAccountDetailResponse>> BindFacebook([FromBody] GameAccountBindFacebookRequest input)
    {
        return BindAsync(account => account.FacebookId == input.FacebookId, account => account.FacebookId = input.FacebookId,
            account => new { account.FacebookId }, AccountErrorCode.AccountFacebookIdByOtherUser);
    }

    /// <summary>
    /// 解绑Facebook账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameAccountDetailResponse))]
    public Task<HttpJsonResultData<GameAccountDetailResponse>> UnbindFacebookGameUser([FromBody] GameAccountUnbindFacebookRequest input)
    {
        return UnbindFacebookAsync(input.Password);
    }

    private Task<HttpJsonResultData<GameAccountDetailResponse>> UnbindFacebookAsync(string? password,
        AccountErrorCode missing = AccountErrorCode.AccountNoBindFacebook)
    {
        return UnbindAsync(account => account.FacebookId, account => account.FacebookId = null, missing,
            password, account => account.EmailPassword ?? string.Empty);
    }
}
