using System.Data;
using Dapper;

namespace ProvaVida.Mobile.Infrastructure.Data;

/// <summary>
/// Handler Dapper para converter <see cref="DateTime"/> de/para TEXT no SQLite.
/// </summary>
/// <remarks>
/// Necessário porque SQLite armazena datas como TEXT no formato ISO 8601.
/// O valor é armazenado como TEXT no formato <c>yyyy-MM-ddTHH:mm:ss.fffffff</c> (sem fuso horário).
/// Registrar via <c>SqlMapper.AddTypeHandler(new DateTimeTypeHandler())</c> antes de
/// executar qualquer query que envolva campos de data/hora que não preservem fuso horário.
/// </remarks>
public class DateTimeTypeHandler : SqlMapper.TypeHandler<DateTime>
{
    /// <inheritdoc/>
    public override void SetValue(IDbDataParameter parameter, DateTime value)
    {
        parameter.DbType = DbType.String;
        parameter.Value = value.ToString("yyyy-MM-ddTHH:mm:ss.fffffff");
    }

    /// <inheritdoc/>
    public override DateTime Parse(object value) =>
        value switch
        {
            DateTime dt => dt,
            string s => DateTime.Parse(s),
            _ => DateTime.Parse(Convert.ToString(value) ?? string.Empty)
        };
}
