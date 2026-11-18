# Remoção, retenção e quota de gravações

Entrega local da #173, posterior ao histórico da PR #184. A exclusão automática permanece
desativada por padrão. Atualizar não agenda a remoção de nenhuma gravação por idade.

## Remoção manual

1. Entre como administrador ativo do escritório e abra **Agenda → Histórico de gravações**.
2. Em uma gravação de teste que possa ser descartada, escolha **Remover arquivos**.
3. Confira empresa/atendimento e leia o alcance da ação. Marque a confirmação e envie.
4. A lista passa a mostrar **Remoção solicitada — arquivos aguardando limpeza**. Novos
   acessos, ranges e downloads são bloqueados para equipe e cliente imediatamente.
5. Quando a limpeza terminar, a lista mostra **Arquivos removidos — histórico preservado**.

Somente administradores podem solicitar a remoção, para empresas disponíveis no histórico
do seu escritório. Membros operacionais e clientes não têm essa capacidade. O formulário
exige antiforgery e confirmação explícita. Pedidos repetidos não duplicam a solicitação.
Capturas/processamentos ativos ou uploads completos ainda sem resultado terminal são recusados.
Ready, Failed e Interrupted são elegíveis; a mídia não precisa ser reproduzível para ser limpa.

Vídeo final, blocos e temporários conhecidos são excluídos permanentemente. Não há desfazer.
Termos, confirmações, autores, recibos, hashes, resultados, concessões e auditoria permanecem
no banco. O pedido registra administrador/motivo, data, reservas, tentativas e conclusão.
Não remove documentos do atendimento, arquivos de outras gravações ou cópias de segurança.

Um stream de leitura/escrita aberto no servidor adia a limpeza; bytes já entregues ao
navegador podem continuar sendo usados. A ação não retira cópias já baixadas ou bufferizadas.
Uma gravação retirada do acesso não volta ao portal só porque a limpeza foi pausada.

## Configuração

Os comandos de atualização permanecem iguais e a migration é aditiva:

```powershell
git switch main
git pull --ff-only
docker compose -f compose.yaml -f compose.https.lan.yaml up -d --build
```

Não apague volumes. `20261118000200_AddRecordingRemovals` não altera capturas/jobs/recibos.

| Configuração | Padrão base/público | Padrão HTTPS LAN | Efeito |
| --- | --- | --- | --- |
| `Recordings:CleanupEnabled` | false | `LAN_RECORDING_CLEANUP_ENABLED=true` | habilita pedidos manuais e worker de limpeza |
| `Recordings:AutomaticRetentionEnabled` | false | `LAN_RECORDING_AUTOMATIC_RETENTION_ENABLED=false` | agenda remoções por idade, se limpeza habilitada |
| `Recordings:RetentionDays` | 30 | `LAN_RECORDING_RETENTION_DAYS=30` | prazo entre 1 e 3650 dias, usado somente com expiração habilitada |

Captura, vídeo, histórico, finalização e limpeza têm flags independentes. Desativar novas
capturas não impede limpar material encerrado. Para pausar a limpeza, configure no `.env`:

```dotenv
LAN_RECORDING_CLEANUP_ENABLED=false
```

Execute `up -d --build` novamente. Pedidos e bloqueios de acesso permanecem; a quota não é
liberada por desligar a função. Retomar a flag permite continuar as solicitações persistidas.

A expiração por idade exige decisão explícita do operador da instalação. O valor 30 é um
parâmetro técnico inicial enquanto a função está desligada. Antes de habilitar, escolha o
prazo e confira as gravações existentes: a política afeta **todos os escritórios da instalação**,
inclusive o acervo anterior, sem nova confirmação por arquivo. Exemplo de ativação opt-in:

```dotenv
LAN_RECORDING_CLEANUP_ENABLED=true
LAN_RECORDING_AUTOMATIC_RETENTION_ENABLED=true
LAN_RECORDING_RETENTION_DAYS=30
```

O prazo conta de FinishedAt para Ready/Failed e de InterruptedAt para Interrupted; não
conta do início da chamada. Material ainda em captura/processamento não é selecionado.
Cada solicitação guarda o prazo/motivo aplicado. Alterar/desligar a expiração impede novos
agendamentos segundo essa configuração, mas **não cancela pedidos já persistidos**.

## Concorrência, retomada e armazenamento

O worker consulta lotes de até 16, a cada dez segundos. Arquivo em uso ou falha de armazenamento
preserva a reserva e adia a tentativa em um minuto. Não carrega mídia inteira na RAM.

Antes de remover, toma o advisory lock dedicado já usado pela finalização e um bloqueio
exclusivo de armazenamento por captura. Uploads, montagens e respostas de mídia seguram
leases compartilhados no sistema de arquivos durante seu I/O. Uma conexão PostgreSQL
perdida não libera um arquivo que outro processo ainda tenha aberto com esse protocolo.
Leituras simultâneas são permitidas. O resultado HTTP descarta o stream e seu lease juntos.

Os arquivos permanentes de controle ficam em `.leases`, fora do diretório de mídia da captura.
Nunca remover/recriar um arquivo `.lock` enquanto a instalação existir. O marcador `.removed`
é gravado antes da exclusão para impedir que uma escrita atrasada recrie arquivos após a
limpeza. Não remova esses controles para tentar recuperar um vídeo.

O worker testa se a exclusão mútua realmente funciona; runtime com file locking desativado
ou armazenamento sem o suporte necessário não autoriza apagar/liberar quota. Use volume
local privado com permissões corretas, uma instância e atualização sem processos de versões
anteriores em paralelo. Não foi homologado NFS/SMB nem implantação com versões misturadas.
Referência da implementação .NET: [SafeFileHandle Unix, v10.0.0](https://github.com/dotnet/runtime/blob/v10.0.0/src/libraries/System.Private.CoreLib/src/Microsoft/Win32/SafeHandles/SafeFileHandle.Unix.cs).

Apenas caminhos derivados do ID e nomes conhecidos são aceitos. Arquivo desconhecido,
diretório inesperado, link simbólico ou erro de disco interrompe a limpeza. Nada fora da
captura é percorrido. Algumas exclusões podem já ter ocorrido antes de uma falha; o pedido
permanece pendente e a repetição conclui o que faltar, sem retirar a auditoria.

Somente depois de excluir os arquivos e confirmar a conclusão no PostgreSQL, sob a mesma
trava de quota do upload, as reservas dessa captura e suas tentativas deixam de ser cobradas.
Não reescreve contadores dos recibos nem ReservedBytes do job. Uma falha/cancelamento entre
exclusão física e commit deixa quota conservadora e pode ser retomada após reinício.
Pequenos metadados de controle e a auditoria permanecem; quota lógica não mede todo o uso do disco.
O limite histórico de dez segmentos por atendimento permanece independente da quota liberada.

Diagnóstico de leitura no banco, sem apagar/alterar estados:

```sql
SELECT "Id", "Reason", "Failure", "Attempts", "NextAttemptAt", "RemovedAt"
FROM recording_removals ORDER BY "RequestedAt" DESC LIMIT 20;
```

InUse indica um lease ocupado; Storage exige verificar volume/permissões/arquivos inesperados.
Logs não incluem caminhos, hashes nem dados de participantes. Não ajuste contadores manualmente.

## Backup e reversão

O procedimento de backup inclui PostgreSQL e todo o volume de gravações, incluindo controles
de lease e marcadores. O smoke test verifica a restauração desses arquivos e permissões.
Não misture banco e volume de instantes diferentes; restaure com o web parado e limpeza
desativada, confira metadados/mídia/concessões e só então retome a operação.

Backups anteriores ainda podem conter mídia removida: esta ação não os altera. Uma restauração
antiga pode restaurar o estado daquela cópia e exige revisão do operador antes de liberar acesso.
A [restauração dirigida de concessões/remoções e mídia](recording-restore-validation.md)
é obrigatória no CI. A homologação do operador no ambiente real continua na #173.

Depois de haver qualquer pedido de remoção, Down recusa apagar a tabela de auditoria. Não
reverta para binário que ignore os bloqueios de remoção. Pause a limpeza e corrija avançando.
Somente em banco descartável ainda sem solicitações é possível reverter/reaplicar a migration.
A revisão geral de navegação/abas continua adiada na #180; produção não é liberada por esta fatia.
