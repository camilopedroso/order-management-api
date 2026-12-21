using Microsoft.Data.SqlClient;

namespace OrderManagement.WarehouseService.Persistence;

/// <summary>The SQL Server error numbers the persistence reacts to.</summary>
internal static class SqlServerErrors
{
    // 2601: a duplicate key in a unique index.
    // 2627: a duplicate key in a unique or primary key constraint.
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    public static bool IsUniqueViolation(SqlException exception)
    {
        bool isUnique = exception.Number
            is UniqueIndexViolation or UniqueConstraintViolation;
        return isUnique;
    }
}
