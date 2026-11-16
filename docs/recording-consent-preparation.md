# Preparação da gravação

> Atualização: a captura local e o envio privado já podem ser testados após novas confirmações da política v2. O estado final é aguardando validação, sem reprodução/download. Veja local-recording-testing.md. O texto abaixo registra a entrega de preparação anterior.

Esta entrega registra o pedido e as confirmações individuais. **Ainda não grava áudio,
vídeo ou tela e não oferece arquivos para baixar.** O atendimento por vídeo/chat continua
independente. A aceitação de um convite não representa confirmação de gravação.

## Testar localmente

```powershell
git pull --ff-only
docker compose -f compose.yaml -f compose.https.lan.yaml up -d --build
```

O aplicativo aplica a migration aditiva e preserva o banco/documentos existentes.
Abra https://192.168.3.4:8443 em contas/sessões distintas. Não precisa reinstalar a CA.

1. Inicie um atendimento no horário confirmado e admita o solicitante. Convide e admita
   individualmente os convidados que participarão, conforme docs/appointment-participants.md.
2. Na sala, abra **Preparação da gravação**. O link abre outra aba para preservar a sala;
   no celular o navegador pode suspender mídia em segundo plano. Faça esta preparação
   antes de entrar na chamada, quando possível.
3. Pelo responsável, clique **Solicitar confirmações**. A proposta inclui responsável,
   solicitante e os convidados atualmente admitidos. Um convite pendente não entra na lista.
4. Cada pessoa abre/atualiza a página em sua própria conta, lê a proposta, marca a caixa e
   confirma por si. O responsável também precisa confirmar. O status só muda para
   **Todos confirmaram** quando todas as pessoas incluídas tiverem confirmado.
5. Teste **Recusar proposta** ou **Retirar minha confirmação**: o pedido deve ser cancelado,
   sem retirar ninguém do atendimento. Um novo pedido deve pedir todas as confirmações de novo.
6. Teste admitir outro convidado, revogar acesso de um convidado admitido e encerrar o
   atendimento. Pedidos anteriores devem ser cancelados; um convidado novo não herda acesso
   nem confirmação ao pedido anterior. Fora da janela ou sem acesso atual, a página é recusada.

A tela avisa que a captura ainda não está disponível. Não há botão que comece MediaRecorder,
permissão adicional de câmera, arquivo armazenado, publicação ou download nesta etapa.

## Contrato para a próxima implementação

As tabelas appointment_recording_consents e appointment_recording_confirmations guardam
política/composição e marcos, separados do convite. Uma solicitação ativa por agendamento,
com trava compartilhada com admissão e encerramento; reenvios iguais não duplicam confirmações.
A identidade vem da sessão, nunca do formulário. Antiforgery protege as mutações Razor.
Mudanças de vínculo são detectadas nas leituras e mutações; o retrato de confirmação não
é uma autorização duradoura. A expiração limita o pedido à janela do atendimento.

A próxima fatia deve implementar lease e confirmação de composição/presença reais do vídeo,
suspensão por mudança, captura/mistura desktop e upload em blocos com sequência/hash/quotas.
Falha/interrupção não pode ser publicada como gravação pronta. Upload de fechamento depois
do fim requer autorização e janela próprias, sem reabrir a sala. Histórico, permissões de
reprodução/download, retenção e backup de mídia ficam na #173. Não reutilizar CanUseVideo ou
State=Confirmed como concessão histórica ou permissão para iniciar captura.
