using System;
using System.Data;
using System.Linq;

namespace Apontamento;

internal static class SetorPlanilhaCruzada
{
    // Mantem a deduplicacao da consulta original antes de somar as horas.
    private const string Base = """
        WITH base AS (
            SELECT g.descricao_servico, g.planilha, g.cliente_os, g.tipo_os,
                   a.quantidadehorastrabalhadas AS ht, a.num_os, a.data,
                   concat_ws(' - ', NULLIF(btrim(f.setor), ''),
                       CASE WHEN upper(btrim(f.sub_setor)) = upper(btrim(f.setor)) THEN NULL
                            ELSE NULLIF(btrim(f.sub_setor), '') END) AS setor,
                   f.nome_apelido, s.semana
            FROM ht.ht a
            JOIN producao.tbl_barcodes b ON b.barcode = a.barcode
            JOIN ht.funcionarios f ON f.codfun = b.codigo
            JOIN ht.t_global g ON g.num_os = a.num_os
            JOIN ht.t_semana s ON s.data = a.data
            WHERE g.tipo_os IN ('RECUPERAÇÃO', 'PEÇA NOVA', 'PROCESSAMENTO', 'RETRABALHO', 'KIT')
              AND f.setor <> 'DIARISTA'
            GROUP BY g.descricao_servico, g.planilha, g.cliente_os, g.tipo_os,
                     a.quantidadehorastrabalhadas, a.num_os, a.data,
                     f.setor, f.sub_setor, f.nome_apelido, s.semana, f.local_galpao
        )
        """;
    internal const string Consulta = Base + """
        SELECT setor, planilha::text AS planilha, SUM(ht) AS ht
        FROM base
        GROUP BY setor, planilha::text
        ORDER BY setor, planilha::text;
        """;
    internal const string ConsultaPeriodo = Base + """
        SELECT cliente_os, setor, semana, planilha::text AS planilha, SUM(ht) AS ht
        FROM base
        WHERE data >= @inicio AND data < @fimExclusivo
        GROUP BY cliente_os, setor, semana, planilha::text
        ORDER BY cliente_os, setor, semana DESC, planilha::text;
        """;

    internal static DataTable Montar(DataTable origem, bool porPeriodo = false)
    {
        var resultado = new DataTable();
        var chaves = porPeriodo ? new[] { "cliente_os", "setor", "semana" } : new[] { "setor" };
        foreach (var chave in chaves)
            resultado.Columns.Add(chave, origem.Columns[chave]!.DataType);
        var planilhas = origem.AsEnumerable().Where(r => !r.IsNull("planilha"))
            .Select(r => r.Field<string>("planilha")!).Distinct(StringComparer.Ordinal)
            .OrderBy(p => p, StringComparer.Ordinal).ToArray();
        if (planilhas.Length + chaves.Length > 16384)
            throw new InvalidOperationException("Quantidade de planilhas excede o limite de colunas do Excel.");
        foreach (var planilha in planilhas)
            resultado.Columns.Add("planilha_" + planilha, origem.Columns["ht"]!.DataType).Caption = planilha;
        var colunas = planilhas.Select((p, i) => (p, i))
            .ToDictionary(x => x.p, x => x.i + chaves.Length, StringComparer.Ordinal);
        // GroupBy preserva a ordem da consulta, inclusive semana DESC.
        foreach (var grupo in origem.AsEnumerable().GroupBy(r =>
                     (Cliente: porPeriodo ? r["cliente_os"] : DBNull.Value,
                      Setor: r["setor"], Semana: porPeriodo ? r["semana"] : DBNull.Value)))
        {
            var linha = resultado.NewRow();
            for (var i = 0; i < chaves.Length; i++)
                linha[i] = grupo.First()[chaves[i]];
            foreach (var registro in grupo)
                if (!registro.IsNull("planilha"))
                    linha[colunas[registro.Field<string>("planilha")!]] = registro["ht"];
            resultado.Rows.Add(linha);
        }
        return resultado;
    }
}
