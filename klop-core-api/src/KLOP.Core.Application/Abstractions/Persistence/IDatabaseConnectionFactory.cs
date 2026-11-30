using System.Data.Common;

namespace KLOP.Core.Application.Abstractions.Persistence;

public interface IDatabaseConnectionFactory
{
    DbConnection CreateConnection();
}
