# 0022 — Finalização persistente e validação privada de gravações

Estado: aceita para implementação de homologação local. Data: 17/11/2026.
Relacionadas: ADR 0012, ADR 0019, estudo ADR 0020 e issues #172/#173.

## Problema

AwaitingValidation comprova recebimento, não um vídeo reproduzível. Alterar o recibo ou
publicar apenas por cabeçalho/hash impediria distinguir upload, processamento e acesso.

## Decisão

Preservar AppointmentRecordingCapture e seus recibos. RecordingFinalization mantém
fila, tentativas, reservas e resultado interno. Complete enfileira atomicamente; uploads
antigos completos podem gerar jobs. Um lock PostgreSQL por captura, em conexão dedicada
não pooled, protege a tentativa; operações de reserva/resultado usam a mesma trava de
quota do upload, sem transação longa durante a decodificação.

O arquivo é montado por streaming em caminho privado gerado no servidor. SHA-256 liga os
bytes recebidos à cópia antes e depois da inspeção. FFprobe identifica os streams e conta
frames; FFmpeg decodifica até o fim, com protocolo/formato restritos, saída e tempo
limitados. Somente então rename e resultado Ready são persistidos. Uma tentativa antiga
não pode finalizar outra; resultado terminal e escopo são protegidos. Política de validação e fingerprint das
versões/flags dos executáveis são preservados para identificar como a mídia foi aprovada.

Executáveis externos do pacote da distribuição são uma nova dependência da imagem,
não um motor de vídeo C# ou biblioteca vinculada ao produto. Preservar e identificar
versões, flags, copyrights e licenças reais; não presumir LGPL puro nem autorizar
redistribuição comercial por esta decisão. Uso interno do produto permanece vigente.

## Consequências

- Sem nova infraestrutura de mídia, mudança no consentimento ou reprodução pública.
- Até três tentativas; quota inclui cada cópia antes da escrita e conserva cobranças de
  tentativas anteriores. A #173 deverá implementar retenção/liberação supervisionada.
- Crash antes do commit pode deixar órfão, removido na retomada; erro após commit não
  autoriza apagar arquivo que possa estar referenciado.
- Ready é resultado interno, sem concessão histórica. A #173 revalidará acesso antes de servir.
- Decoder acrescenta CPU/tamanho de imagem; capacidade e reuniões longas exigem homologação.
- Limites por alocação/threads não substituem isolamento e limites de recurso operacionais.
- Captura/vídeo ainda exigem uma instância. Exclusão mútua do job não distribui o registro de presença.
- Detalhes de operação, rollback e testes em [recording-finalization.md](../recording-finalization.md).
