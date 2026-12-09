using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.PlayerAccounts;

/// <summary>
/// Oyuncu hesabına dokunan komutların ortak adımları: oyuncu var mı, kısıt kontrolü (değer veren işlemde engel), hesabı yükleme,
/// defter işlemini ekleme ve tek transaction'da kaydetme.
/// </summary>
public sealed class AccountSession(IPlayerAccountRepository accounts, IPlayerStatusQuery players, IFinanceUnitOfWork unitOfWork)
{
    public async Task<Result<PlayerAccount>> Load(TenantId tenantId, Guid playerId, bool valueGiving, CancellationToken ct)
    {
        var player = await players.GetStatus(tenantId, playerId, ct);
        if (player is null)
        {
            return FinanceErrors.PlayerNotFound;
        }

        if (valueGiving && player.IsRestricted)
        {
            return FinanceErrors.PlayerRestricted;
        }

        return await accounts.GetAccount(tenantId, playerId, ct);
    }

    public void Add(PlayerAccountTransaction transaction) => accounts.Add(transaction);

    public Task Commit(CancellationToken ct) => unitOfWork.Commit(ct);
}
