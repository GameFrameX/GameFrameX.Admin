using GameFrameX.Client.Api.GameAccount.Dto;

namespace GameFrameX.Client.Api.GameAccount;

public partial class GameAccountController
{
    /// <summary>
    /// 绑定谷歌账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameAccountDetailResponse))]
    public Task<HttpJsonResultData<GameAccountDetailResponse>> BindGoogleGameUser([FromBody] GameAccountBindGoogleRequest input)
    {
        return BindAsync(account => account.GoogleId == input.GoogleId, account => account.GoogleId = input.GoogleId,
            account => new { account.GoogleId }, AccountErrorCode.AccountGoogleIdByOtherUser);
    }

    /// <summary>
    /// 解绑谷歌账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameAccountDetailResponse))]
    public Task<HttpJsonResultData<GameAccountDetailResponse>> UnbindGoogleGameUser([FromBody] GameAccountUnbindGoogleRequest input)
    {
        return UnbindGoogleAsync(input.Password);
    }

    private Task<HttpJsonResultData<GameAccountDetailResponse>> UnbindGoogleAsync(string? password)
    {
        return UnbindAsync(account => account.GoogleId, account => account.GoogleId = null, AccountErrorCode.AccountNoBindGoogleId,
            password, account => account.Password);
    }
}
