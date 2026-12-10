using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Apontamento.DataBase;
using Dapper;
using Npgsql;
using NpgsqlTypes;

namespace Apontamento.Views.Producao;

internal sealed class TurnoFuncionarioRepository
{
    internal sealed class Registro
    {
        public string dia { get; set; } = "";
        public string? entrada { get; set; }
        public string? saida_almoco { get; set; }
        public string? entrada_almoco { get; set; }
        public string? saida { get; set; }
        public bool? folga { get; set; }
    }
    private const string SnapshotSql = """
        SELECT COALESCE(jsonb_agg(to_jsonb(t) ORDER BY t.cod_linha_turno)::text, '[]')
        FROM ht.tbl_turno_catraca t WHERE codfun = ANY(@ids)
        """;
    public async Task<(string Snapshot, List<Registro> Registros)> Carregar(int[] ids)
    {
        await using var db = DbConnectionFactory.Create();
        await db.OpenAsync();
        await using var tx = await db.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead);
        var snapshot = await db.ExecuteScalarAsync<string>(SnapshotSql, new { ids }, tx) ?? "[]";
        var registros = ids.Length == 1
            ? (await db.QueryAsync<Registro>("""
                SELECT dia, entrada::text, saida_almoco::text, entrada_almoco::text, saida::text, folga
                FROM ht.tbl_turno_catraca WHERE codfun = @id ORDER BY cod_linha_turno
                """, new { id = ids[0] }, tx)).ToList()
            : new List<Registro>();
        if (registros.GroupBy(r => r.dia.Trim().ToUpperInvariant()).Any(g => g.Count() > 1))
            throw new InvalidOperationException("Funcionario com dias duplicados. Corrija os registros no banco antes de definir o turno.");
        await tx.CommitAsync();
        return (snapshot, registros);
    }
    public static DateTime? Horario(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? null : DateTime.Today.Add(TimeSpan.Parse(texto, CultureInfo.InvariantCulture));

    public async Task Salvar(int[] ids, TurnoDia[] dias, string snapshot)
    {
        if (ids.Length == 0 || dias.Length == 0) throw new InvalidOperationException("Selecione funcionarios e ao menos um dia.");
        var horas = dias.ToDictionary(d => d.Dia, d => d.Calcular());
        await using var db = DbConnectionFactory.Create();
        await db.OpenAsync();
        await using var tx = await db.BeginTransactionAsync();
        // Serializa inclusoes mesmo sem indice unico, inclusive contra outros clientes.
        await db.ExecuteAsync("LOCK TABLE ht.tbl_turno_catraca IN SHARE ROW EXCLUSIVE MODE", transaction: tx, commandTimeout: 15);
        var atual = await db.ExecuteScalarAsync<string>(SnapshotSql, new { ids }, tx) ?? "[]";
        if (atual != snapshot) throw new InvalidOperationException("O turno foi alterado em outra estacao. Feche e abra a janela novamente.");
        foreach (var id in ids)
        foreach (var dia in dias)
        {
            var existentes = (await db.QueryAsync<int>("""
                SELECT cod_linha_turno FROM ht.tbl_turno_catraca
                WHERE codfun=@id AND upper(trim(dia))=@dia
                """, new { id, dia = dia.Dia }, tx)).ToArray();
            if (existentes.Length > 1)
                throw new InvalidOperationException($"Funcionario {id}: dia {dia.Dia} duplicado. Nenhuma alteracao foi gravada.");
            await using var cmd = new NpgsqlCommand(existentes.Length == 0 ? """
                INSERT INTO ht.tbl_turno_catraca
                    (codfun, dia, hora_padrao, entrada, saida_almoco, entrada_almoco, saida, folga)
                VALUES (@codfun, @dia, @horas, @entrada, @saida_almoco, @entrada_almoco, @saida, @folga)
                """ : """
                UPDATE ht.tbl_turno_catraca SET dia=@dia, hora_padrao=@horas,
                    entrada=@entrada, saida_almoco=@saida_almoco, entrada_almoco=@entrada_almoco,
                    saida=@saida, folga=@folga WHERE cod_linha_turno=@linha AND codfun=@codfun
                """, db, tx);
            cmd.Parameters.AddWithValue("codfun", id);
            cmd.Parameters.AddWithValue("dia", dia.Dia);
            cmd.Parameters.AddWithValue("horas", horas[dia.Dia]);
            cmd.Parameters.AddWithValue("folga", dia.Folga);
            if (existentes.Length == 1) cmd.Parameters.AddWithValue("linha", existentes[0]);
            void Hora(string nome, DateTime? valor) =>
                cmd.Parameters.Add(nome, NpgsqlDbType.Time).Value = dia.Folga ? DBNull.Value : (object?)valor?.TimeOfDay ?? DBNull.Value;
            Hora("entrada", dia.Entrada); Hora("saida_almoco", dia.SaidaAlmoco);
            Hora("entrada_almoco", dia.EntradaAlmoco); Hora("saida", dia.Saida);
            if (await cmd.ExecuteNonQueryAsync() != 1) throw new InvalidOperationException("Nao foi possivel gravar o turno.");
        }
        // Valida a semana efetiva de cada funcionario, incluindo os dias nao alterados.
        foreach (var id in ids)
        {
            var semana = (await db.QueryAsync<Registro>("""
                SELECT dia, entrada::text, saida_almoco::text, entrada_almoco::text, saida::text, folga
                FROM ht.tbl_turno_catraca WHERE codfun = @id
                """, new { id }, tx)).ToArray();
            var nomes = semana.Select(r => r.dia.Trim().ToUpperInvariant()).ToArray();
            if (nomes.Length != 7 || nomes.Distinct().Count() != 7 || TurnoDia.Dias.Except(nomes).Any())
                throw new InvalidOperationException($"Funcionario {id}: cadastre os sete dias da semana, sem duplicidades. Nenhuma alteracao foi gravada.");
            if (semana.Count(r => r.folga == true) != 2)
                throw new InvalidOperationException($"Funcionario {id}: a semana deve ter exatamente duas folgas. Nenhuma alteracao foi gravada.");
            double total = 0;
            foreach (var r in semana)
            {
                var dia = new TurnoDia(r.dia)
                {
                    Entrada = Horario(r.entrada), SaidaAlmoco = Horario(r.saida_almoco),
                    EntradaAlmoco = Horario(r.entrada_almoco), Saida = Horario(r.saida),
                    Folga = r.folga == true
                };
                total += dia.Calcular();
            }
            if (total > 42 + 1e-9)
                throw new InvalidOperationException($"Funcionario {id}: total semanal de {total:N2} horas excede o limite de 42 horas. Nenhuma alteracao foi gravada.");
        }
        await tx.CommitAsync();
    }
}

