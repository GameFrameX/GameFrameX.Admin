using GameFrameX.Client.Api.GameAccount.Dto;

namespace GameFrameX.Client.Api.GameAccount;

public partial class GameAccountController
{
    /// <summary>
    /// 绑定Apple账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameAccountDetailResponse))]
    public Task<HttpJsonResultData<GameAccountDetailResponse>> BindAppleGameUser([FromBody] GameAccountBindAppleRequest input)
    {
        return BindAsync(account => account.AppleId == input.AppleId, account => account.AppleId = input.AppleId,
            account => new { account.AppleId }, AccountErrorCode.AccountAppleIdByOtherUser);
    }

    /// <summary>
    /// 解绑Apple账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameAccountDetailResponse))]
    public Task<HttpJsonResultData<GameAccountDetailResponse>> UnbindAppleGameUser([FromBody] GameAccountUnbindAppleRequest input)
    {
        return UnbindAppleAsync(input.Password);
    }

    private Task<HttpJsonResultData<GameAccountDetailResponse>> UnbindAppleAsync(string? password)
    {
        return UnbindAsync(account => account.AppleId, account => account.AppleId = null, AccountErrorCode.AccountNoBindAppleId,
            password, account => account.Password);
    }
}
