# Finalização privada de gravações

Estado: finalização privada implementada para homologação local. Reprodução/download
autorizados evoluíram no [histórico de gravações](recording-history.md); Ready isoladamente
continua sem conceder acesso.

## O que muda

O upload completo continua com RecordingCaptureState.AwaitingValidation, preservando seu
recibo e manifesto. RecordingFinalization é uma entidade separada com Pending, Processing,
Ready ou Failed. Ready significa que a cópia privada passou pela inspeção/decodificação;
não concede acesso ao cliente, não publica a mídia e não cria rota de reprodução.

Complete cria o job na mesma transação do recibo. O worker também encontra uploads completos
anteriores sem job, permitindo processar gravações existentes. Capturas interrompidas não
entram na fila. O processamento não depende de uma sala ou aba continuar aberta.

## Atualizar e controlar

Na pasta habitual, mesma instalação e mesmos volumes:

```powershell
git pull --ff-only
docker compose -f compose.yaml -f compose.https.lan.yaml up -d --build
```

Esses comandos destinam-se à main após a integração da PR desta entrega. Durante revisão,
usar a branch explicitamente indicada na PR. Não usar down -v nem apagar volumes.

O perfil LAN passa Recordings:FinalizationEnabled=true por padrão. Para pausar somente
a finalização, definir LAN_RECORDING_FINALIZATION_ENABLED=false no .env e executar up
novamente. LAN_RECORDING_ENABLED=false desliga captura e worker; desligar vídeo também
desliga gravação. Base/público mantêm ambas as flags false. Nenhuma chave de API é exigida.

Migration aditiva 20261117000100_AddRecordingFinalizations cria a fila e seu FK composto
por captura/escritório/cliente/agendamento. O perfil habitual aplica as migrations.
Não há mudança nos originais nem exclusão dos blocos recebidos. Cada job preserva a política
webm-v2/1; Ready registra também SHA-256 das versões/flags efetivas de FFmpeg e ffprobe,
permitindo identificar o build que validou a mídia. Política incompatível não é aprovada.

## Processamento e integridade

1. Selecionar apenas uploads completos e jobs elegíveis; backlog limitado por consulta.
2. Tomar advisory lock por captura em conexão PostgreSQL dedicada não compartilhada com
   o pool; manter essa conexão durante a tentativa, sem longa transação de dados.
3. Sob a mesma trava de quota do upload, revalidar estado, reservar a cópia e persistir
   número da tentativa antes de começar I/O.
4. Remover tentativas anteriores não referenciadas, sem tocar nos blocos.
5. Concatenar por stream de 64 KiB, conferindo escopo, sequência, manifesto, tamanhos e
   hashes; comparar também o hash dos bytes escritos com o fluxo de origem.
6. Inspecionar streams, contar frames decodificados de vídeo e áudio e decodificar todo
   o arquivo para destino nulo. Conferir novamente hash/tamanho da cópia após a inspeção.
7. Sob trava de quota, conferir conexão e número da tentativa; promover o arquivo por
   rename no mesmo diretório/volume, persistindo Ready somente após todos os controles.

Arquivos ficam em capture-id/finalization/attempt-NN.partial ou attempt-NN.webm, dentro
do volume privado já existente. IDs/nomes são gerados no servidor; arquivos 600 e diretório
de finalização 700. O chamador não fornece caminhos. Nenhum vídeo é carregado inteiro em
memória, colocado no banco, enviado pelo SignalR ou exposto em wwwroot.

Uma queda entre rename e commit pode deixar um arquivo sem resultado publicado.
A próxima tentativa remove esse órfão. Uma falha de confirmação do commit não apaga
automaticamente um arquivo que já possa estar referenciado por Ready.

## Inspeção de mídia e limites

FFmpeg e ffprobe são executáveis do pacote da distribuição instalado na imagem Docker;
sem wrapper NuGet ou novo serviço hospedado. Usam lista de argumentos, sem shell,
stdin fechado, protocolo de entrada file e demuxer matroska/webm. A versão v2 aceita
no máximo dois streams: um VP8 960x540 e um Opus 48 kHz mono/estéreo, ambos com frames decodificados.
Ausência de áudio, outro formato, duração acima do segmento selado mais três segundos,
erro/aviso de mídia incompleta ou saída de processo excessiva impedem Ready.

Como Matroska fornece pacotes completos, +noparse+nofillin evita a etapa redundante de
AVParser (que apresenta erro espúrio em determinados builds de Opus); o decoder continua
ativo na contagem de frames e na decodificação integral. Os testes incluem corrupção real
de um pacote Opus sem alterar container/cabeçalho e exigem sua rejeição. As flags são
restritas a esse contrato de formato/codecs; não são uma política genérica para outros formatos.

A leitura de stdout/stderr é drenada com captura limitada a 64 KiB por stream; saída
bruta, caminhos e mensagens do decoder não entram nos logs nem no registro do job.
Há um thread de codec e limite por alocação do decoder, que não equivale a um limite
total de memória do processo. Processos são encerrados com seus filhos ao cancelar ou
exceder o prazo. Os limites de CPU/memória do contêiner precisam de homologação operacional.

Prazo padrão do processamento: 180 segundos, configurável em
Recordings:ValidationTimeoutSeconds entre 5 e 600. Um worker serial atende cada instância.
A aplicação de vídeo continua suportando somente uma instância; os testes de exclusão
mútua não certificam operação distribuída da sala.

## Falhas, reinício e quota

Até três tentativas por captura. Falha de armazenamento ou timeout deixa Pending com
espera de trinta segundos; esgotamento vira Failed. Mídia inválida falha sem repetição.
Cancelamento da aplicação deixa Processing persistido, apaga o temporário quando possível
e solta a conexão; o próximo worker retoma sob a trava. Uma conexão perdida não concede
direito de finalizar uma tentativa substituída.

Cada tentativa reserva SourceBytes adicionais sob a mesma quota do escritório, antes
de criar arquivo. As reservas anteriores permanecem cobradas de forma conservadora,
mesmo após limpeza de órfãos, pois um processo desconectado ainda pode possuir um handle.
Assim, o teto contábil é blocos de origem mais até três cópias reservadas. Falta de quota
adia sem consumir tentativa e mantém captura/chat/vídeo disponíveis segundo seus limites.

A finalização isolada não libera reservas. A [fatia de retenção](recording-retention.md)
permite remoção supervisionada e liberação de quota, sem alterar recibos. Não editar o contador nem apagar
arquivos/volumes manualmente para contornar quota.

O worker limpa temporários de sua tentativa, tentativas órfãs antes de retomar e os
artefatos não referenciados após falha terminal confirmada. Falhas físicas de exclusão
continuam cobradas e exigem diagnóstico; uma indisponibilidade de disco não vira sucesso.

## Backup, reversão e operação

O volume accounting_recordings já faz parte da cópia/restauração; agora o ensaio inclui
também a subpasta de mídia finalizada e permissões. O PostgreSQL preserva a fila junto às
demais tabelas. Parar o web para backup interrompe capturas e processamento ativo; os jobs
podem retomar depois. Validar uma recuperação do ambiente real antes de produção.

Down remove apenas a nova tabela/constraint, preservando capturas e recibos; perde os
resultados de finalização, que podem ser reconstruídos dos originais após reaplicar.
Os arquivos físicos permanecem. Desativar o worker e preparar limpeza/reconciliação das
cópias antes de voltar ao código antigo, cuja quota não conhece essas cópias. A reversão
de schema é testada, mas não é instrução para downgrade de uma instalação em uso.

As licenças variam por build: pacotes da distribuição podem incluir GPL. A imagem preserva
copyrights da distribuição e registra versões/flags em /usr/share/accounting-office/media.
CI identifica o pacote e recusa --enable-nonfree; a aplicação não reivindica propriedade do
FFmpeg. Uma distribuição futura exige revisar as obrigações das versões e dependências
efetivas. A licença interna do produto não foi alterada.

Fontes primárias: [FFmpeg](https://ffmpeg.org/ffmpeg.html),
[ffprobe](https://ffmpeg.org/ffprobe.html) e [licenciamento](https://ffmpeg.org/legal.html) e [opções de formato](https://ffmpeg.org/ffmpeg-formats.html).

## Evidências e próxima entrega

Testes usam WebM sintético real e cenários independentes de mídia truncada, upload legado,
reinício/órfãos, concorrência, timeout, falha de armazenamento, quota, imutabilidade,
scope no banco, migration e worker hospedado. Os testes nativos do compositor permanecem.
Isso não substitui reunião longa/dispositivos físicos, conectividade entre redes ou prova
de recuperação de cada gravação real já enviada pelo responsável.

A #172 segue acompanhando a homologação. A #173 entrega histórico, concessões atuais
independentes da janela da sala, reprodução/download, publicação/revogação e retenção.
A revisão de navegação #180 continua adiada. O termo de consentimento permanece compatível:
sem reprodução/download nesta etapa.
