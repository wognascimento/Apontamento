using Apontamento.DataBase;
using Dapper;
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;

namespace Apontamento.Views.Producao;

internal sealed class DiaEscala
{
    public int Codigo { get; set; }
    public string Nome { get; set; } = "";
    public string Setor { get; set; } = "";
    public string Subsetor { get; set; } = "";
    public DateTime Data { get; set; }
    public string Semana { get; set; } = "";
    public DateTime? Admissao { get; set; }
    public DateTime? Demissao { get; set; }
    public bool PendenteEm(DateTime hoje) => Data.Date <= hoje.Date &&
        (Admissao == null || Data.Date >= Admissao.Value.Date) &&
        (Demissao == null || Data.Date <= Demissao.Value.Date) && Falta > 0;
    public string Dia => TurnoDia.Dias[(int)Data.DayOfWeek];
    public string? EntradaPadrao { get; set; }
    public string? SaidaAlmocoPadrao { get; set; }
    public string? EntradaAlmocoPadrao { get; set; }
    public string? SaidaPadrao { get; set; }
    public bool FolgaPadrao { get; set; }
    public string? Entrada { get; set; }
    public string? SaidaAlmoco { get; set; }
    public string? EntradaAlmoco { get; set; }
    public string? Saida { get; set; }
    public decimal? Normais { get; set; }
    public decimal Extras { get; set; }
    public decimal Apontadas { get; set; }
    public string Tipo { get; set; } = "";
    public int Revisao { get; set; }
    public bool Fechada { get; set; }
    public string Autor { get; set; } = "";
    public decimal? Previstas => Normais + Extras;
    public decimal? Falta => Previstas.HasValue ? Math.Max(0, Previstas.Value - Apontadas) : null;
    public decimal? Excesso => Previstas.HasValue ? Math.Max(0, Apontadas - Previstas.Value) : null;
    public string Situacao => Previstas == null ? "Sem escala" :
        Excesso > 0 ? "Excedente" : Previstas == 0 ? Tipo :
        Falta == 0 ? "Apontado" : Apontadas > 0 ? "Parcial" :
        Data > DateTime.Today ? "Previsto" : "Não apontado";
    public string Texto => Previstas == 0 && Apontadas == 0 ? Tipo :
        $"{Apontadas:N2} / {Previstas?.ToString("N2") ?? "-"}";
    public Brush Cor => Situacao switch
    {
        "Não apontado" => Brushes.MistyRose, "Parcial" => Brushes.LemonChiffon,
        "Apontado" => Brushes.Honeydew, "Excedente" => Brushes.PeachPuff,
        "Folga" => Brushes.Gainsboro, "Feriado" => Brushes.LightBlue,
        "Férias" or "Afastamento" => Brushes.Lavender, _ => Brushes.White
    };
    public void UsarPadrao()
    {
        Tipo = FolgaPadrao ? "Folga" : "Trabalho";
        Entrada = FolgaPadrao ? null : EntradaPadrao;
        SaidaAlmoco = FolgaPadrao ? null : SaidaAlmocoPadrao;
        EntradaAlmoco = FolgaPadrao ? null : EntradaAlmocoPadrao;
        Saida = FolgaPadrao ? null : SaidaPadrao;
        Normais = HorasDecimais(Turno());
        Extras = 0;
    }
    public TurnoDia Turno() => new(Dia)
    {
        Entrada = TurnoFuncionarioRepository.Horario(Entrada),
        SaidaAlmoco = TurnoFuncionarioRepository.Horario(SaidaAlmoco),
        EntradaAlmoco = TurnoFuncionarioRepository.Horario(EntradaAlmoco),
        Saida = TurnoFuncionarioRepository.Horario(Saida),
        Folga = Tipo != "Trabalho"
    };
    public static decimal? HorasDecimais(TurnoDia turno) => turno.Horas is double h
        ? decimal.Round((decimal)h, 2, MidpointRounding.AwayFromZero) : null;

    public void AplicarTurno(TurnoDia turno, string tipo)
    {
        turno.Calcular();
        Tipo = tipo;
        Entrada = turno.Entrada?.ToString("HH:mm:ss");
        SaidaAlmoco = turno.SaidaAlmoco?.ToString("HH:mm:ss");
        EntradaAlmoco = turno.EntradaAlmoco?.ToString("HH:mm:ss");
        Saida = turno.Saida?.ToString("HH:mm:ss");
        Normais = HorasDecimais(turno);
    }
    public DiaEscala Copia() => (DiaEscala)MemberwiseClone();
}

internal sealed class SemanaPessoa(DiaEscala[] dias)
{
    public DiaEscala[] Dias { get; } = dias;
    public string Nome => Dias[0].Nome;
    public int Codigo => Dias[0].Codigo;
    public string Setor => Dias[0].Setor;
    public string Subsetor => Dias[0].Subsetor;
    public decimal Normais => Dias.Sum(d => d.Normais ?? 0);
    public decimal Extras => Dias.Sum(d => d.Extras);
    public decimal Apontadas => Dias.Sum(d => d.Apontadas);
    public decimal Falta => Dias.Where(d => d.Data <= DateTime.Today).Sum(d => d.Falta ?? 0);
    public string Estado => Dias.Any(d => d.Fechada) ? "Fechada" :
        Dias.Any(d => d.Normais == null) ? "Sem escala" :
        Dias.Any(d => d.Revisao == 0) ? "Padrão" : "Planejada";

    public void Validar()
    {
        foreach (var d in Dias.Where(d => d.Normais == null))
            throw new InvalidOperationException($"{Nome}, {d.Dia}: informe entrada e saída e confira o intervalo de almoço.");
        if (Dias.Any(d => d.Normais == null || d.Normais < 0 || d.Extras < 0 || d.Previstas > 24 ||
            (d.Tipo == "Trabalho") != (d.Normais > 0) || decimal.Round(d.Extras,2) != d.Extras ||
            decimal.Round(d.Normais.Value,2) != d.Normais))
            throw new InvalidOperationException($"{Nome}: informe horas decimais com até duas casas, positivas nos dias trabalhados e zero normal nos demais. Máximo diário: 24 h.");
        if (Dias.Length == 7 && Dias.Count(d => d.Tipo == "Folga") != 2)
            throw new InvalidOperationException($"{Nome}: marque exatamente duas folgas.");
        if (Normais > 42) throw new InvalidOperationException($"{Nome}: limite de 42 horas normais. Lance as extras separadamente.");
    }
}

internal sealed class PeriodoEscala
{
    public string Semana { get; set; } = "";
    public DateTime Inicio { get; set; }
    public DateTime Fim { get; set; }
    public override string ToString() => $"Semana {Semana} · {Inicio:dd/MM/yyyy} a {Fim:dd/MM/yyyy}";
}

internal static class EscalaDados
{
    public static async Task<List<PeriodoEscala>> Calendario()
    {
        await using var db = DbConnectionFactory.Create();
        if (!await db.ExecuteScalarAsync<bool>("""
            SELECT count(*)=4 FROM pg_attribute WHERE attrelid=to_regclass('ht.tbl_escala_producao')
            AND attname IN ('entrada','saida_almoco','entrada_almoco','saida') AND NOT attisdropped
            """))
        {
            using var sql = new StreamReader(typeof(EscalaDados).Assembly.GetManifestResourceStream("EscalaSemanal.sql")!);
            await db.ExecuteAsync(sql.ReadToEnd());
        }
        // Separa semanas de mesmo número em anos diferentes sem cortar a virada de ano.
        return (await db.QueryAsync<PeriodoEscala>("""
            WITH datas AS (SELECT DISTINCT data::date AS dia, semana::text AS semana FROM ht.t_semana WHERE semana IS NOT NULL),
            grupos AS (SELECT *, dia - (row_number() over(partition by semana order by dia))::int AS grupo FROM datas)
            SELECT semana, min(dia)::timestamp AS inicio, max(dia)::timestamp AS fim
            FROM grupos GROUP BY semana, grupo ORDER BY inicio
            """)).ToList();
    }

    public static async Task<List<SemanaPessoa>> Ler(string area, PeriodoEscala p)
    {
        var dados = await LerDias(area,p.Inicio,p.Fim);
        return dados.GroupBy(d => d.Codigo).Select(g => new SemanaPessoa(g.ToArray())).ToList();
    }

    public static async Task<DataTable> Pendencias(string area)
    {
        var hoje = DateTime.Today;
        var calendario = await Calendario();
        var tabela = new DataTable();
        foreach (var nome in new[] { "Departamento", "Código", "Funcionário", "Setor", "Subsetor",
            "Semana", "Data", "Normais", "Extras previstas", "Previstas", "Apontadas", "Pendentes", "Situação" })
            tabela.Columns.Add(nome, typeof(object));

        // Limita os dados em memória sem deixar de consultar dias sem nenhum lançamento.
        foreach (var lote in calendario.Where(p => p.Inicio <= hoje).Chunk(5))
        {
            var fim = lote[^1].Fim < hoje ? lote[^1].Fim : hoje;
            var dias = await LerDias(area,lote[0].Inicio,fim);
            foreach (var d in dias.Where(d => d.PendenteEm(hoje)))
                tabela.Rows.Add(area,d.Codigo,d.Nome,d.Setor,d.Subsetor,d.Semana,d.Data.ToString("dd/MM/yyyy"),
                    d.Normais,d.Extras,d.Previstas,d.Apontadas,d.Falta,d.Situacao);
        }
        return tabela;
    }

    private static async Task<IEnumerable<DiaEscala>> LerDias(string area, DateTime inicio, DateTime fim)
    {
        await using var db = DbConnectionFactory.Create();
        const string pcp = """
            SELECT f.codfun AS codigo, f.nome_apelido AS nome, f.setor, f.sub_setor AS subsetor,
                f.data_admissao::timestamp AS admissao, f.data_demissao::timestamp AS demissao
            FROM ht.funcionarios f WHERE (f.data_demissao IS NULL OR f.data_demissao >= @inicio)
              AND f.exibir_furo = '-1'
              AND (f.data_admissao IS NULL OR f.data_admissao <= @fim)
            """;
        const string projetos = """
            SELECT DISTINCT ON (fp.cod_func) fp.cod_func AS codigo, fp.nome_func AS nome,
                coalesce(f.setor,fp.departamento) AS setor, f.sub_setor AS subsetor,
                f.data_admissao::timestamp AS admissao, least(fp.data_demissao,f.data_demissao)::timestamp AS demissao
            FROM ht.t_funcionario_proj fp JOIN ht.funcionarios f ON f.codfun=fp.cod_func
            WHERE fp.departamento=@area AND fp.cod_func IS NOT NULL
              AND f.exibir_furo = '-1'
              AND (fp.data_demissao IS NULL OR fp.data_demissao>=@inicio)
              AND (f.data_admissao IS NULL OR f.data_admissao<=@fim)
            ORDER BY fp.cod_func, fp.nome_func
            """;
        const string horasPcp = """
            SELECT coalesce(h.codfun,b.codigo) AS codigo, h.data::date AS dia,
                round(sum(h.quantidadehorastrabalhadas)::numeric,2) AS horas
            FROM ht.ht h LEFT JOIN (
                SELECT barcode,min(codigo) AS codigo FROM producao.tbl_barcodes
                GROUP BY barcode HAVING count(DISTINCT codigo)=1
            ) b ON h.codfun IS NULL AND b.barcode=h.barcode
            WHERE h.data>=@inicio AND h.data<@fim + interval '1 day' GROUP BY 1,2
            """;
        const string horasProjeto = """
            SELECT cod_func AS codigo, data::date AS dia, round(sum(hora_trabalhada)::numeric,2) AS horas
            FROM ht.t_apontamento_horas WHERE data>=@inicio AND data<@fim + interval '1 day' GROUP BY 1,2
            """;
        var dados = await db.QueryAsync<DiaEscala>($"""
            WITH pessoas AS ({(area=="PCP" ? pcp : projetos)}),
            horas AS ({(area=="PCP" ? horasPcp : horasProjeto)}),
            turnos AS (
                SELECT codfun, upper(trim(dia)) AS dia,
                    bool_or(folga) AS folga, max(entrada) AS entrada, max(saida_almoco) AS saida_almoco,
                    max(entrada_almoco) AS entrada_almoco, max(saida) AS saida
                FROM ht.tbl_turno_catraca GROUP BY 1,2 HAVING count(*)=1
            ), escalas AS (
                SELECT DISTINCT ON (data,codfun) * FROM ht.tbl_escala_producao
                WHERE area=@area AND data BETWEEN @inicio AND @fim ORDER BY data,codfun,revisao DESC
            )
            SELECT f.*, s.dia::timestamp AS data, s.semana, e.normais, e.extras, e.tipo,
                t.folga AS folgapadrao, t.entrada::text AS entradapadrao, t.saida::text AS saidapadrao,
                t.saida_almoco::text AS saidaalmocopadrao, t.entrada_almoco::text AS entradaalmocopadrao,
                e.entrada::text, e.saida_almoco::text AS saidaalmoco, e.entrada_almoco::text AS entradaalmoco, e.saida::text,
                e.revisao, e.fechada, e.alterado_por AS autor, h.horas AS apontadas
            FROM pessoas f CROSS JOIN (
                SELECT data::date AS dia, min(semana::text) AS semana FROM ht.t_semana
                WHERE data BETWEEN @inicio AND @fim AND semana IS NOT NULL GROUP BY 1
            ) s
            LEFT JOIN turnos t ON t.codfun=f.codigo AND t.dia=(@dias)[extract(dow FROM s.dia)::int+1]
            LEFT JOIN escalas e ON e.codfun=f.codigo AND e.data=s.dia
            LEFT JOIN horas h ON h.codigo=f.codigo AND h.dia=s.dia
            ORDER BY f.nome,f.codigo,s.dia
            """, new { area, inicio, fim, dias=TurnoDia.Dias });
        foreach (var d in dados)
        {
            if (d.Revisao == 0) d.UsarPadrao();
            else if (d.Entrada != null || d.Saida != null) d.Normais = DiaEscala.HorasDecimais(d.Turno());
        }
        return dados;
    }

    public static async Task Salvar(string area, List<SemanaPessoa> pessoas, bool reabrir = false)
    {
        await using var db = DbConnectionFactory.Create();
        await db.OpenAsync();
        await using var tx = await db.BeginTransactionAsync();
        foreach (var pessoa in pessoas.OrderBy(f => f.Codigo))
        {
            pessoa.Validar();
            foreach (var d in pessoa.Dias)
            {
                var n = await db.ExecuteAsync("""
                    INSERT INTO ht.tbl_escala_producao(area,codfun,data,revisao,normais,extras,tipo,fechada,
                        entrada,saida_almoco,entrada_almoco,saida)
                    SELECT @area,@Codigo,@data,@Revisao+1,@Normais,@Extras,@Tipo,@Fechada,
                        CAST(@Entrada AS time),CAST(@SaidaAlmoco AS time),CAST(@EntradaAlmoco AS time),CAST(@Saida AS time)
                    WHERE NOT @reabrir OR EXISTS (
                      SELECT 1 FROM ht.tbl_escala_producao WHERE area=@area AND codfun=@Codigo AND data=@data
                      AND revisao=@Revisao AND fechada AND alterado_por=current_user)
                    ON CONFLICT DO NOTHING
                    """, new { area,d.Codigo,d.Data,d.Revisao,d.Normais,d.Extras,d.Tipo,d.Fechada,reabrir,
                        d.Entrada,d.SaidaAlmoco,d.EntradaAlmoco,d.Saida },tx);
                if (n != 1) throw new InvalidOperationException("Escala alterada por outro usuário ou reabertura não autorizada. Atualize a consulta.");
            }
        }
        await tx.CommitAsync();
    }
}
