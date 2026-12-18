CREATE TABLE IF NOT EXISTS ht.tbl_escala_producao (
    area text NOT NULL CHECK (area IN ('PCP','PROJETOS','ARTES')),
    codfun integer NOT NULL,
    data date NOT NULL,
    revisao integer NOT NULL CHECK (revisao > 0),
    normais numeric(4,2) NOT NULL CHECK (normais >= 0),
    extras numeric(4,2) NOT NULL CHECK (extras >= 0),
    tipo text NOT NULL CHECK (tipo IN ('Trabalho','Folga','Feriado','Férias','Afastamento')),
    fechada boolean NOT NULL,
    alterado_por text NOT NULL DEFAULT current_user,
    alterado_em timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (area, data, codfun, revisao),
    CHECK (normais + extras <= 24),
    CHECK ((tipo='Trabalho') = (normais > 0))
);
-- Conceder SELECT e INSERT às funções autorizadas do Apontamento.
ALTER TABLE ht.tbl_escala_producao
    ADD COLUMN IF NOT EXISTS entrada time,
    ADD COLUMN IF NOT EXISTS saida_almoco time,
    ADD COLUMN IF NOT EXISTS entrada_almoco time,
    ADD COLUMN IF NOT EXISTS saida time;

