-- Fase 8 (task 8.6): auditoria dos disparos manuais de backup pelo Admin
-- (RF-806.2 + RF-807.4), fora da tabela de episódios. Só nome do arquivo,
-- tamanho, duração e erro sem segredo — senha nunca é gravada.
CREATE TABLE IF NOT EXISTS backups_admin (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    status VARCHAR(30) NOT NULL,
        -- 'sucesso' | 'falhou' | 'desativado'
    arquivo VARCHAR(200) NULL,
    tamanho_bytes BIGINT NULL,
    duracao_ms BIGINT NULL,
    erro TEXT NULL,              -- motivo da falha, sem segredo
    criado_em TIMESTAMP WITH TIME ZONE NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS idx_backups_admin_criado
    ON backups_admin (criado_em DESC);
