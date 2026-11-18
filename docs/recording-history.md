# Histórico, reprodução e acesso às gravações

Entrega de homologação local da #173. Remoção manual, retenção opt-in e liberação de quota
evoluíram na [fatia de retenção](recording-retention.md). Exclusão automática é false por padrão;
recibos, concessões e auditoria são preservados mesmo após a remoção dos arquivos.

## Usar com uma gravação já validada

Na instalação habitual, após integrar esta entrega à main:

```powershell
git switch main
git pull --ff-only
docker compose -f compose.yaml -f compose.https.lan.yaml up -d --build
```

Não apague volumes. A migration aditiva `20261118000100_AddRecordingAccess` preserva as
gravações anteriores. Não é necessário gravar novamente uma mídia que já esteja `Ready`.

Na **Agenda de atendimentos**, abra **Histórico de gravações**. A lista inclui gravações
antigas, mesmo depois dos sete dias mostrados pela agenda, em páginas de 25 registros.
O link **Gravações deste atendimento** filtra por agendamento. Horários usam o fuso do escritório.
O upload pode continuar `AwaitingValidation`: somente o job separado `Ready` habilita a mídia.
Envio interrompido, validação em andamento ou falha não são apresentados como vídeo disponível.

Use **Assistir gravação** para abrir o player WebM e **Baixar gravação** para obter o arquivo.
Se o vídeo falhar, atualize a página para conferir o acesso e a disponibilidade; não apague o banco.
A homologação real deve confirmar áudio dos dois lados, avanço, duração e download completo.

## Permissões

- Equipe ativa, exceto Viewer: administradores acessam o escritório; outros membros precisam
  de atribuição atual na carteira da empresa. Empresa deve estar Active ou Onboarding.
- Gravações nascem privadas do escritório. Participação na sala e confirmação do termo não
  concedem acesso histórico ao cliente.
- Em **Gerenciar acesso**, selecione cada contato da empresa e marque **Permitir assistir**
  e/ou **Permitir baixar**. Novas concessões exigem contato ativo com identidade habilitada no portal.
- **Salvar permissões** aplica somente ao contato daquele formulário. Desmarcar ambas revoga.
  Mudar permissões encerra a concessão anterior e registra outra; repetir o mesmo pedido não duplica.
- No portal, **Histórico de gravações** mostra somente as gravações compartilhadas com aquele
  contato. Uma pessoa pode ter download sem player ou player sem a ação de download.
- Outra empresa/escritório, perda de carteira, inativação, bloqueio de sessão ou revogação
  impedem novas requisições, inclusive HEAD e range.

Assistir exige entregar bytes ao navegador. A separação de permissões controla as ações do
sistema; não é DRM e não impede capturas ou cópias do conteúdo recebido. Revogar não retira
arquivos já baixados nem bytes já entregues/bufferizados, e não interrompe uma resposta em curso.

## Operação e manutenção

`Recordings:HistoryEnabled` é independente das flags de captura, finalização e vídeo ao vivo.
Padrão false; o overlay HTTPS LAN usa `LAN_RECORDING_HISTORY_ENABLED=true` por padrão.
Defina false e recrie o web para pausar o histórico sem apagar mídia. Base/público não o habilitam.
Desligar novas capturas não remove o acesso a gravações já autorizadas.

Contrato Application: `IRecordingHistoryService`; autorização atual/consulta EF em
`RecordingHistoryService`, sem reutilizar `IAppointmentRoomAccess` nem sua janela temporal.
O adaptador HTTP valida security stamp antes de usar o ID da identidade; nenhum ID de ator
recebido de formulário ou rota determina a autorização.

`IRecordingMediaStorage` permite trocar o armazenamento em outra entrega. O adaptador local
abre somente o arquivo final da tentativa persistida em Ready, confere tamanho e SHA-256
no mesmo handle, reposiciona e passa sua propriedade ao resultado HTTP. Cada pedido confere
o arquivo inteiro com buffer limitado, inclusive range: isso tem custo de leitura proporcional
ao arquivo e exige medição de capacidade antes de ampliar o uso. Não carrega a reunião na RAM.
Arquivo ausente, divergente ou política incompatível falha antes de entregar bytes.

Rotas GET/HEAD autenticadas: `/api/recordings/{id}/content` e `/api/recordings/{id}/download`.
Respostas usam `video/webm`, range nativo, `private, no-store`, `nosniff`, proteção de recurso
same-origin e nome de download gerado pelo servidor. Caminhos físicos e blocos não são expostos.
Mutações usam formulários Razor com antiforgery. O volume privado precisa permanecer restrito
ao processo e à operação autorizada; não há rota estática nem link público permanente.

Concessões são serializadas por advisory lock transacional por gravação. FKs compostas
impedem concessão a contato de outra empresa. Auditoria tipada acrescentável registra
concessões/revogações e requisições autorizadas de mídia; não afirma que alguém assistiu até
o fim ou concluiu o download. Novos ranges/HEAD também produzem registros. SaveChanges
síncrono e assíncrono protegem concessões encerradas e atividades contra reescrita/exclusão.

Backup: manter PostgreSQL e o volume `accounting_recordings` juntos, pelo procedimento já
documentado. As novas tabelas entram na cópia integral do banco e a mídia final já está no
volume. Restauração física específica das novas concessões continua no aceite operacional
da #173; não declarar produção liberada apenas com os testes de aplicação.

Reversão: prefira pausar HistoryEnabled/CleanupEnabled conforme o que precisa interromper.
Depois de um pedido de remoção, a migration de retenção recusa Down para preservar a auditoria.
Não volte a binário que ignore os bloqueios; corrija avançando, sem apagar banco ou volumes.

## Roteiro de homologação

1. Atualizar sem apagar volumes; abrir uma gravação Ready anterior depois do fim da sala.
2. Conferir áudio, imagem, avanço e download. Conferir outra página de histórico quando houver.
3. Como cliente sem concessão, confirmar ausência na lista e bloqueio de uma URL copiada.
4. Liberar só assistir; confirmar player e download negado. Depois testar só baixar.
5. Revogar e solicitar outro trecho/novo download. Repetir com perda de carteira e inativação.
6. Confirmar isolamento entre empresas/escritórios e rejeição de arquivo ausente/corrompido.
7. Em ambiente descartável, restaurar banco e volume juntos e conferir mídia e concessões.

Retenção, remoção, limpeza de tentativas e quota liberada estão na fatia de retenção da #173.
A [restauração dirigida de metadados reais e mídia](recording-restore-validation.md)
é exercitada pelo CI; o aceite operacional no ambiente real continua pendente. A revisão geral de navegação/continuidade de abas permanece adiada na #180.
