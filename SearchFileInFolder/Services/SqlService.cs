using CoreUtils.Models;
using Microsoft.Data.SqlClient;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data;
using System.Reflection;
using System.Text;

namespace SearchFileInFolder.Services
{
    public class SqlService
    {
        private string _connectionStrings;
        public SqlService(string connectionStrings)
        {
            _connectionStrings = connectionStrings;
        }

        public async Task CreateTableAsync(string tableName, Dictionary<string, string> columns, CancellationToken cancellationToken = default)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(tableName))
                    throw new ArgumentException("Table name is required.");

                if (columns == null || columns.Count == 0)
                    throw new ArgumentException("At least one column is required.");


                var sb = new StringBuilder();
                sb.AppendLine($@"CREATE TABLE @tableName (");
                int i = 0;
                foreach (var column in columns)
                {
                    sb.Append($"    [{column.Key}] {column.Value}");

                    if (i < columns.Count - 1)
                        sb.Append(",");

                    sb.AppendLine();
                    i++;
                }

                sb.AppendLine(");");

                using var connection = new SqlConnection(_connectionStrings);
                await connection.OpenAsync(cancellationToken);

                using var command = new SqlCommand(sb.ToString(), connection);
                command.Parameters.AddWithValue("@tableName", tableName);

                await command.ExecuteNonQueryAsync(cancellationToken);
            }
            catch (Exception)
            {

                throw;
            }
        }

        public async Task CreateTableIfNotExistsAsync(string tableName, Dictionary<string, string> columns, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(tableName))
                throw new ArgumentException("Table name is required.");

            if (columns == null || columns.Count == 0)
                throw new ArgumentException("Columns definition is required.");

            var sb = new StringBuilder();

            sb.AppendLine($@"
                            IF NOT EXISTS (
                                SELECT 1 
                                FROM sys.tables 
                                WHERE name = @TableName
                            )
                            BEGIN
                                CREATE TABLE [{tableName}] (");

            int i = 0;
            foreach (var col in columns)
            {
                sb.Append($"    [{col.Key}] {col.Value}");
                if (i < columns.Count - 1)
                    sb.Append(",");
                sb.AppendLine();
                i++;
            }

            sb.AppendLine(")");
            sb.AppendLine("END");

            using var conn = new SqlConnection(_connectionStrings);
            await conn.OpenAsync(cancellationToken);

            using var cmd = new SqlCommand(sb.ToString(), conn);
            cmd.Parameters.AddWithValue("@TableName", tableName);

            await cmd.ExecuteNonQueryAsync(cancellationToken);
            Console.WriteLine();
            Logger.Info("Table is Ready");
        }


        public async Task<int> DeleteAsync(string tableName, string columnName, object value, CancellationToken cancellationToken = default)
        {

            try
            {
                var sql = $@"DELETE FROM [{tableName}] WHERE [{columnName}] = @Value";

                using var connection = new SqlConnection(_connectionStrings);
                await connection.OpenAsync(cancellationToken);

                using var command = new SqlCommand(sql, connection);
                command.Parameters.AddWithValue("@Value", value ?? DBNull.Value);


                var id = await command.ExecuteNonQueryAsync(cancellationToken);
                Console.WriteLine();
                Logger.Info($"Removed records successfully: '{value}'.");
                return id;
            }
            catch (Exception)
            {
                throw;
            }
        }

        public async Task BulkInsertAsync<TKey, TValue>(string tableName, ConcurrentDictionary<TKey, TValue> data, CancellationToken ct = default)
        {
            try
            {
                if (data == null || data.IsEmpty)
                    return;

                var table = new DataTable();

                var properties = typeof(TValue)
                    .GetProperties(BindingFlags.Public | BindingFlags.Instance);

                foreach (var prop in properties)
                {
                    var propType = Nullable.GetUnderlyingType(prop.PropertyType)
                                   ?? prop.PropertyType;

                    table.Columns.Add(prop.Name, propType);
                }

                foreach (var item in data.Values)
                {
                    var row = table.NewRow();

                    foreach (var prop in properties)
                    {
                        var value = prop.GetValue(item) ?? DBNull.Value;
                        row[prop.Name] = value;
                    }

                    table.Rows.Add(row);
                }

                // 4️⃣ Bulk Copy
                using var connection = new SqlConnection(_connectionStrings);
                await connection.OpenAsync(ct);

                using var bulkCopy = new SqlBulkCopy(connection, SqlBulkCopyOptions.TableLock, null)
                {
                    DestinationTableName = tableName,
                    BatchSize = 10000,
                    BulkCopyTimeout = 0
                };

                // 5️⃣ Dynamic ColumnMappings
                foreach (DataColumn column in table.Columns)
                {
                    bulkCopy.ColumnMappings.Add(column.ColumnName, column.ColumnName);
                }

                await bulkCopy.WriteToServerAsync(table, ct);
                Console.WriteLine();
                Logger.Info($"Inserted {table.Rows.Count} records successfully.");
            }
            catch (Exception)
            {

                throw;
            }
        }

    }
}
