-- Fase 8 (task 8.5): registro dos testes de envio disparados pelo Admin
-- (RF-805.4), fora da tabela de episódios para não contaminar a máquina de
-- estados da Fase 7. Só o destino mascarado persiste — o integral nunca
-- é gravado.
CREATE TABLE IF NOT EXISTS testes_envio_admin (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    canal VARCHAR(20) NOT NULL,  -- 'email' | 'whatsapp' | 'sms' | 'ligacao'
    destino_mascarado VARCHAR(200) NOT NULL,
    status VARCHAR(30) NOT NULL,
        -- 'enviado' | 'falhou' | 'desativado' | 'nao_atendida' (ligação)
    provedor_id VARCHAR(200) NULL,
    erro TEXT NULL,              -- motivo da falha, sem segredo
    criado_em TIMESTAMP WITH TIME ZONE NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS idx_testes_envio_admin_criado
    ON testes_envio_admin (criado_em DESC);
