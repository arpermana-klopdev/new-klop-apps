using KLOP.Core.Application.Abstractions.Persistence;

namespace KLOP.Core.Infrastructure.Persistence;

public sealed class CoreUnitOfWork(IDatabaseConnectionFactory connectionFactory) : IUnitOfWork
{
    public async Task<IUnitOfWorkTransaction> BeginAsync(CancellationToken cancellationToken)
    {
        var connection = connectionFactory.CreateConnection();
        try
        {
            await connection.OpenAsync(cancellationToken);
            var transaction = await connection.BeginTransactionAsync(cancellationToken);
            return new CoreUnitOfWorkTransaction(connection, transaction);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private sealed class CoreUnitOfWorkTransaction(
        System.Data.Common.DbConnection connection,
        System.Data.Common.DbTransaction transaction) : IUnitOfWorkTransaction
    {
        private bool _completed;

        public System.Data.Common.DbConnection Connection { get; } = connection;
        public System.Data.Common.DbTransaction Transaction { get; } = transaction;

        public async Task CommitAsync(CancellationToken cancellationToken)
        {
            await Transaction.CommitAsync(cancellationToken);
            _completed = true;
        }

        public async Task RollbackAsync(CancellationToken cancellationToken)
        {
            await Transaction.RollbackAsync(cancellationToken);
            _completed = true;
        }

        public async ValueTask DisposeAsync()
        {
            if (!_completed)
            {
                await Transaction.RollbackAsync(CancellationToken.None);
            }

            await Transaction.DisposeAsync();
            await Connection.DisposeAsync();
        }
    }
}
