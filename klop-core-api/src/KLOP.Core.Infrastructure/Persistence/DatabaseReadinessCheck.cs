using System.Data.Common;
using Dapper;
using KLOP.Core.Application.Abstractions.Persistence;
using KLOP.Core.Application.Interfaces;

namespace KLOP.Core.Infrastructure.Persistence;

public sealed class DatabaseReadinessCheck(IDatabaseConnectionFactory connectionFactory) : IReadinessCheck
{
    public async Task<bool> IsReadyAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = connectionFactory.CreateConnection();
            await connection.OpenAsync(cancellationToken);
            var result = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT 1",
                cancellationToken: cancellationToken));
            return result == 1;
        }
        catch (DbException)
        {
            return false;
        }
    }
}
