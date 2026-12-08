using Microsoft.EntityFrameworkCore;
using ModMove.Application.Common.Interfaces.Persistence;
using ModMove.Domain.Entities;
using ModMove.Domain.Enums;

namespace ModMove.Infrastructure.Persistence.Repositories;

public sealed class DriverWalletRepository(ApplicationDbContext dbContext)
    : Repository<DriverWallet>(dbContext), IDriverWalletRepository
{
    public Task<DriverWallet?> GetByDriverProfileIdAsync(long driverProfileId, CancellationToken cancellationToken = default) =>
        Set.FirstOrDefaultAsync(w => w.DriverProfileId == driverProfileId, cancellationToken);

    public Task<DriverWallet?> GetByDriverProfileIdWithTransactionsAsync(long driverProfileId, CancellationToken cancellationToken = default) =>
        Set.Include(w => w.Transactions)
            .FirstOrDefaultAsync(w => w.DriverProfileId == driverProfileId, cancellationToken);

    public Task<DriverWallet?> GetByTransactionIdWithTransactionsAsync(long transactionId, CancellationToken cancellationToken = default) =>
        Set.Include(w => w.Transactions)
            .FirstOrDefaultAsync(w => w.Transactions.Any(t => t.Id == transactionId), cancellationToken);

    public Task<bool> HasOrderSettlementAsync(long orderId, CancellationToken cancellationToken = default) =>
        DbContext.Set<WalletTransaction>().AnyAsync(
            t => t.OrderId == orderId
                && (t.TransactionType == WalletTransactionType.TripEarning
                    || t.TransactionType == WalletTransactionType.CommissionDeduction),
            cancellationToken);
}
