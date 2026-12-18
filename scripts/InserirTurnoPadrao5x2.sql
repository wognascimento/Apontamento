-- Funcionários ativos: cadastra a semana ou preenche dias sem horários.
-- Preserva horários parciais e folgas já marcadas em dias úteis.
-- Para simular, substitua o COMMIT final por ROLLBACK antes de executar.
BEGIN;
SET LOCAL lock_timeout = '15s';
LOCK TABLE ht.tbl_turno_catraca IN SHARE ROW EXCLUSIVE MODE;

CREATE TEMP TABLE resumo_turno_5x2 ON COMMIT DROP AS
WITH jornada AS (
    SELECT TIME '07:00' AS entrada, TIME '12:00' AS saida_almoco,
           TIME '13:00' AS entrada_almoco, TIME '16:24' AS saida
), dias(ordem, dia, folga) AS (
    VALUES (1, 'DOMINGO', TRUE),
           (2, 'SEGUNDA-FEIRA', FALSE),
           (3, 'TERÇA-FEIRA', FALSE),
           (4, 'QUARTA-FEIRA', FALSE),
           (5, 'QUINTA-FEIRA', FALSE),
           (6, 'SEXTA-FEIRA', FALSE),
           (7, 'SÁBADO', TRUE)
), padrao AS (
    SELECT d.ordem, d.dia,
           CASE WHEN NOT d.folga THEN j.entrada END AS entrada,
           CASE WHEN NOT d.folga THEN j.saida_almoco END AS saida_almoco,
           CASE WHEN NOT d.folga THEN j.entrada_almoco END AS entrada_almoco,
           CASE WHEN NOT d.folga THEN j.saida END AS saida,
           d.folga,
           CASE WHEN d.folga THEN 0 ELSE
               EXTRACT(EPOCH FROM ((j.saida_almoco - j.entrada)
                                 + (j.saida - j.entrada_almoco))) / 3600.0
           END AS hora_padrao
    FROM dias d CROSS JOIN jornada j
), atualizados AS (
    UPDATE ht.tbl_turno_catraca t
    SET dia = p.dia, entrada = p.entrada, saida_almoco = p.saida_almoco,
        entrada_almoco = p.entrada_almoco, saida = p.saida,
        folga = p.folga, hora_padrao = p.hora_padrao
    FROM ht.funcionarios f, padrao p
    WHERE f.codfun = t.codfun AND f.data_demissao IS NULL
      AND translate(upper(trim(t.dia)), 'ÇÁ', 'CA') = translate(p.dia, 'ÇÁ', 'CA')
      AND t.entrada IS NULL AND t.saida_almoco IS NULL
      AND t.entrada_almoco IS NULL AND t.saida IS NULL
      AND (p.folga OR t.folga IS NOT TRUE)
      AND (NOT p.folga OR t.folga IS NOT TRUE OR t.hora_padrao IS DISTINCT FROM 0 OR t.dia <> p.dia)
    RETURNING t.codfun
), inseridos AS (
    INSERT INTO ht.tbl_turno_catraca
        (codfun, dia, entrada, saida_almoco, entrada_almoco, saida, folga, hora_padrao)
    SELECT f.codfun, d.dia, d.entrada, d.saida_almoco, d.entrada_almoco,
           d.saida, d.folga, d.hora_padrao
    FROM ht.funcionarios f
    CROSS JOIN padrao d
    WHERE f.data_demissao IS NULL
      AND NOT EXISTS (
          SELECT 1 FROM ht.tbl_turno_catraca t WHERE t.codfun = f.codfun
      )
    ORDER BY f.codfun, d.ordem
    RETURNING codfun
)
SELECT codfun, COUNT(*) AS dias_inseridos, 0::bigint AS dias_atualizados FROM inseridos GROUP BY codfun
UNION ALL
SELECT codfun, 0::bigint, COUNT(*) FROM atualizados GROUP BY codfun;

SELECT r.codfun, r.dias_inseridos, r.dias_atualizados, COUNT(*) AS dias_cadastrados,
       COUNT(*) FILTER (WHERE t.folga) AS folgas,
       ROUND(SUM(t.hora_padrao)::numeric, 2) AS horas_semanais
FROM resumo_turno_5x2 r
JOIN ht.tbl_turno_catraca t ON t.codfun = r.codfun
GROUP BY r.codfun, r.dias_inseridos, r.dias_atualizados
ORDER BY r.codfun;

COMMIT;
