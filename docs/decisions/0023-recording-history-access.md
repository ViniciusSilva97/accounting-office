# ADR 0023 — Acesso histórico às gravações

Estado: aceito para homologação local. Data: 17/11/2026. Evolui ADR 0022 e issue #173.

## Decisão

Histórico usa um contrato próprio, independente do horário e da presença da sala ao vivo.
Ready é requisito de integridade, não autorização. Equipe ativa com carteira atual (ou admin
do escritório), exceto Viewer, pode consultar; cliente recebe concessão explícita individual.
Assistir e baixar são capacidades separadas. Revogação vale para novas requisições.

Concessões são acrescentáveis com revogação terminal e substituição por nova linha;
advisory lock e índice único impedem concessões atuais concorrentes divergentes. FKs compostas
isolam contatos por empresa. Atividades têm um único ator tipado e são imutáveis.

O armazenamento permanece privado. Um adaptador verifica o arquivo final por tamanho e hash
antes de transferir um stream seekable ao HTTP. Range não dispensa autorização ou integridade.
A aplicação revalida o acesso após a leitura de verificação e antes da entrega do stream.

## Consequências

Conferir o hash em cada requisição tem custo proporcional ao tamanho da mídia; medir antes de
ampliar capacidade. O modelo não oferece DRM, revogação de cópias ou interrupção de respostas
em curso. Termos/recibos de captura continuam preservados. Retenção e liberação segura das
reservas exigem outra PR da #173. Nenhuma autorização pública ou de produção é concedida.

Operação, limites e aceite: [histórico](../recording-history.md).
