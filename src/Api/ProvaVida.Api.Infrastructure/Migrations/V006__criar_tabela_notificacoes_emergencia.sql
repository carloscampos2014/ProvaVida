-- Fase 7 (task 7.5): registro dos episódios de emergência e de cada
-- tentativa de envio. A unicidade (usuario_id, data_ultimo_checkin, tipo,
-- canal, tentativa) é a trava de idempotência (RF-704.3): repetir o ciclo
-- do worker, reiniciar a API ou cair no meio de um acionamento não duplica
-- envio já registrado.
CREATE TABLE IF NOT EXISTS notificacoes_emergencia (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    usuario_id UUID NOT NULL REFERENCES usuarios(id) ON DELETE CASCADE,
    data_ultimo_checkin DATE NOT NULL,        -- o D do episódio
    tipo VARCHAR(20) NOT NULL,  -- 'episodio' | 'aviso_usuario' |
                                -- 'acionamento' | 'retorno'
    canal VARCHAR(20) NOT NULL, -- 'nenhum' (episodio) | 'email' |
                                -- 'whatsapp' | 'sms' | 'ligacao'
    tentativa INT NOT NULL DEFAULT 1,
    destino VARCHAR(200) NULL,  -- e-mail/telefone; NULL na linha de estado
    status VARCHAR(30) NOT NULL,
        -- episodio: 'heartbeat_ativo' | 'aguardando_resposta' |
        --           'cancelado' | 'disparado'
        -- tentativa: 'tentando' | 'enviado' | 'falhou' | 'desativado'
    janela_expira_em TIMESTAMP WITH TIME ZONE NULL,     -- camada 2
    proxima_tentativa_em TIMESTAMP WITH TIME ZONE NULL, -- retry da ligação
    provedor_id VARCHAR(200) NULL,
    erro TEXT NULL,             -- motivo da falha, sem segredo
    criado_em TIMESTAMP WITH TIME ZONE NOT NULL DEFAULT NOW(),
    atualizado_em TIMESTAMP WITH TIME ZONE NOT NULL DEFAULT NOW(),
    CONSTRAINT uq_notificacao_episodio_tipo_canal_tentativa
        UNIQUE (usuario_id, data_ultimo_checkin, tipo, canal, tentativa)
);

CREATE INDEX IF NOT EXISTS idx_notificacoes_usuario_criado
    ON notificacoes_emergencia (usuario_id, criado_em);

CREATE INDEX IF NOT EXISTS idx_notificacoes_janela
    ON notificacoes_emergencia (janela_expira_em)
    WHERE tipo = 'episodio' AND status = 'aguardando_resposta';

CREATE INDEX IF NOT EXISTS idx_notificacoes_proxima_tentativa
    ON notificacoes_emergencia (proxima_tentativa_em)
    WHERE tipo = 'episodio' AND status = 'disparado';

-- Marca da última detecção diária executada (recuperação RF-701.6): sem
-- ela, um reinício da API não saberia se a detecção das 20h50 de hoje já
-- rodou. Linha única (id = 1).
CREATE TABLE IF NOT EXISTS notificacoes_emergencia_worker_estado (
    id INT PRIMARY KEY CHECK (id = 1),
    ultima_deteccao DATE NULL,
    atualizado_em TIMESTAMP WITH TIME ZONE NOT NULL DEFAULT NOW()
);

INSERT INTO notificacoes_emergencia_worker_estado (id, ultima_deteccao)
VALUES (1, NULL)
ON CONFLICT (id) DO NOTHING;
