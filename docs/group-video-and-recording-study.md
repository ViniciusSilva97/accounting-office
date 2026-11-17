# Reuniões em grupo e gravações: estudo de implementação própria em .NET

> Atualização: captura/upload integrados; finalização persistente implementada para homologação local, com inspeção/decodificação e resultado separado do recibo AwaitingValidation. Publicação/reprodução/download ainda pendentes na #173. Consulte recording-finalization.md. As propostas e o spike abaixo são contexto histórico, não declaração de disponibilidade de todo o estudo.

> Preparação integrada: pedidos e confirmações individuais são persistidos. Essa etapa não inicia captura, não produz arquivo e não substitui o lease/roster de vídeo a implementar. Veja `recording-consent-preparation.md`. O restante deste estudo continua planejado.

> Atualização de implementação: a malha para até quatro pessoas foi implementada como
> opção de homologação, reaproveitando #170. Grupo permanece desligado no perfil público;
> o HTTPS LAN permite o teste com `LAN_GROUP_VIDEO_ENABLED`. Quatro contextos nativos e
> testes .NET são verificações automatizadas, não benchmark físico/produção. Use o roteiro
> em `local-https-testing.md`. Gravação e histórico de mídia deste estudo seguem planejados.

Data: 15/11/2026. Base inspecionada: b34eafee7105bd1b63b1ec8be2eaa87befb9a2f7.
Escopo: integrantes cadastrados da empresa e do escritório na sala, gravação vinculada
ao atendimento, histórico, reprodução e download autorizado. O código atual atende duas pessoas.
Este documento é uma proposta técnica; não significa que reuniões em grupo ou gravação estejam
habilitadas no produto. Há um spike isolado com fontes sintéticas, descrito abaixo.

## Conclusão

Podemos desenvolver essas funções mantendo o backend .NET e reaproveitando o WebRTC/SignalR
existente. O caminho inicial proposto é grupo pequeno em malha WebRTC e gravação composta
no navegador do atendente, com API .NET para autorização, envio, finalização e histórico.
Não exige uma assinatura de vídeo ou uma biblioteca WebRTC nativa em C# na primeira etapa.

Essa proposta reduz serviços adicionais, mas transfere trabalho para os aparelhos. Depende de
testar desempenho em dispositivos reais. Não equivale a um servidor SFU e não oferece gravação
independente da aba do atendente. A quantidade inicial de quatro participantes é hipótese de
dimensionamento a validar, incluindo contato solicitante, atendente e até dois convidados.

Há software aberto que permite uso comercial. Desenvolvimento próprio não é uma necessidade
causada por ausência de licenças comerciais: nossa decisão deve considerar custo operacional,
manutenção, confiabilidade e experiência desejada.

## Alternativas e licenças

| Alternativa | Reaproveitamento | Trabalho adicional e condição |
| --- | --- | --- |
| ASP.NET Core/SignalR + WebRTC/MediaRecorder do navegador | Maior reaproveitamento da aplicação atual; controle do produto em .NET | Implementar convites, malha limitada, gravação e armazenamento. APIs do navegador não são um servidor pronto. ASP.NET Core tem licença MIT [1]. |
| LiveKit + Egress | Servidor de mídia e gravação prontos para integrar | Servidor principal Apache 2.0 [2]; revisar também versões, SDKs, Egress e dependências efetivamente distribuídas. Preservar LICENSE/NOTICE e avisos aplicáveis. É possível compor produto comercial; não é obrigatório contratar a nuvem. |
| SIPSorcery em C# | WebRTC/RTP/ICE em .NET [3] | Biblioteca de base, não uma reunião com gravação pronta. Licença atual inclui BSD e restrição geográfica adicional [4]; não classificá-la como BSD puro nem assumir licença de outra versão. Ficaria fora da dependência inicial. |
| FFmpeg/ffprobe | Validação de arquivo, remux e conversão posterior | Licença depende da compilação: LGPL, componentes GPL e builds nonfree têm condições diferentes [5]. Verificar binário, codecs, flags e distribuição; um wrapper NuGet não elimina essas obrigações. |
| SFU inteiramente nosso em C# | Controle sobre a mídia no servidor | Exigiria transporte, controle de congestionamento, retransmissão, feedback RTP/RTCP, qualidade, compatibilidade e operação. Não é requisito para implementar o produto e não é a primeira entrega recomendada. |

Não foi incorporado código de terceiros por copiar exemplos neste estudo. O spike é código
original do projeto e usa o Playwright já presente. A tabela é uma triagem de dependências,
não uma auditoria completa da cadeia nem uma garantia jurídica de redistribuição. Antes de
vender uma instalação distribuída, fixar versões/digests, registrar dependências e respectivos
avisos e distinguir distribuição de binários de operação de um serviço. Não prometer propriedade
exclusiva sobre bibliotecas de terceiros ou usar marcas alheias como marca do nosso produto.

### Licença atual do nosso produto

LICENSE, NOTICE.md e ADR 0003 atualmente descrevem uso proprietário interno da entidade
autorizada, com restrições de redistribuição e venda. O pedido atual permite estudar uma futura
oferta comercial. Esta pesquisa não altera esses documentos nem publica uma licença de venda.
Antes de oferecer instalações ou módulos a terceiros, revisar o modelo comercial e os textos
do próprio produto, além dos componentes. Ter dependências compatíveis não resolve sozinho
o licenciamento da distribuição final.

## O que já existe e onde reaproveitar

| Arquivo/componente atual | Reaproveitamento e alteração necessária |
| --- | --- |
| Domain/Appointments/Appointment e atividades | Agendamento, empresa, conversa, responsável, janela e histórico. Acrescentar participantes como modelo explícito; não mudar RequestedById/AssigneeId para simular convidados. |
| Infrastructure/Appointments/AppointmentRoomAccess.cs | Gate comum a páginas, mensagens, documentos e vídeo. Hoje exige RequestedById ou AssigneeId; acrescentar convidados admitidos sem retirar as verificações de empresa, carteira e horário. |
| Api/Video/VideoAuthorization.cs | Sessão atual, security stamp, usuário e isolamento por escritório. Usar o mesmo gate para cada participante, sem aceitar identidades escolhidas pelo browser. |
| Api/Video/VideoRoomRegistry.cs | Trava, limite global e limitação de sinais. Hoje permite um usuário por lado e bloqueia pares do mesmo lado; precisa de identidade individual e lista de peers. |
| Api/Video/VideoSessionCoordinator.cs e VideoSessionWorker.cs | Join/Signal/Heartbeat, revogação e encerramento. Hoje notificam um Other; passar a notificar todos os peers autorizados. |
| Api/wwwroot/appointment-video.js | Captura por clique, liberação de dispositivos, negociação, controles, saída e tela. Hoje usa uma variável rtc; transformar em Map por conexão remota, preservando geração e fila de negociação por par. |
| Application/Appointments/AppointmentRoomReader.cs e handlers de documentos | Manter listagem/download com as permissões próprias de cada usuário. Convite à sala não entrega documentos internos. |
| Api/Realtime/LiveMessageService.cs | Gate, trava do agendamento e idempotência. Revisar os leitores/avisos do chat para convidados; não alterar só o gate de vídeo e deixar chat quebrado ou amplo demais. |
| Infrastructure/Storage/LocalClientDocumentStorage.cs | Reaproveitar padrões de streaming, SHA-256, nome seguro e escrita temporária/atômica. A classe aceita PDF/imagens e tem teto padrão de 10 MiB: não usar esse endpoint para vídeos. |
| Auditoria, EF Core, PostgreSQL e workers existentes | Persistir convites, admissão, consentimento, concessões de acesso e jobs de finalização. Conteúdo de vídeo fica fora do banco. |
| IAppointmentVideoMediaAdapter | Reutilizar emissão ICE local/TURN. A interface atual só fornece configuração ICE; ela não é uma abstração suficiente de SFU. |

Uma eventual migração para SFU exige outro contrato de sessão de mídia/credenciais e frontend
compatível. Não prometer troca de provedor com apenas uma linha de configuração. A agenda, as
permissões, os arquivos e o histórico podem permanecer independentes dessa troca.

## Participantes e permissões

Proposta de primeira fatia:

- O atendente responsável convida contatos ativos da mesma empresa e membros ativos do mesmo
  escritório que já tenham acesso ao cliente. Não há convidados anônimos ou de outra empresa.
- Cadastro sozinho não concede acesso. Cada convidado precisa de convite válido e admissão
  individual, além de sessão atual e permissões de origem.
- O solicitante e o responsável mantêm o fluxo atual. A sala continua ligada à mesma empresa,
  conversa e janela; não é possível trocar ClientId ou ConversationId pelo formulário.
- Convite persistido: identificador, AppointmentId, OfficeId, ator convidado tipado, quem convidou,
  datas, aceite, admissão e revogação. Impedir duplicidade com chave única e concorrência no banco.
- Aceite ou presença não altera carteira, acesso a documentos ou papel administrativo.
- Entrada recusada após revogação, inativação, cancelamento, encerramento ou expiração.
  Revalidar também em sinais entre dois convidados e no worker, mesmo sem nova ação do usuário.
- O responsável modera a primeira versão. Delegação de moderação é uma evolução explícita,
  não um efeito implícito de ser administrador ou de participar pelo escritório.
- Conservar auditoria de entrada/saída, admissão, expulsão e falhas, sem gravar SDP/ICE,
  credenciais TURN, cookies ou conteúdo da conversa nos logs operacionais.

### Ajustes da malha de vídeo

No navegador, criar um RTCPeerConnection para cada peer remoto. Usar lista de participantes
na resposta de Join e identidade visual obtida do backend. A regra polite/impolite deve ser
determinística para cada par, por exemplo pela ordem de identificadores opacos de sessão.
O booleano IsPortal atual não distingue dois integrantes do mesmo lado e não pode continuar
sendo o critério de colisão de ofertas.

Uma conexão por usuário e agendamento; máximo inicial proposto de quatro pessoas por sala.
Pares precisam pertencer à mesma sala e continuar autorizados nos dois extremos. Conservar
limites de payload/taxa e medi-los com vários pares antes de ajustá-los. Não trafegar áudio,
vídeo ou blocos da gravação pelos hubs SignalR. Em redes diferentes, manter TURN autenticado;
o teste direto na LAN não prova conectividade pública.

## Gravação própria no navegador e backend .NET

### Captura e composição

O atendente inicia a gravação de forma explícita em Chrome/Edge desktop na primeira versão.
O navegador compõe as imagens autorizadas em canvas, gera uma faixa de vídeo por captureStream
[6], mistura faixas de áudio por Web Audio [7] e usa MediaRecorder [8].
Gravar vídeo local sozinho não inclui automaticamente vídeo/áudio dos outros participantes.

Começar com WebM compatível com os navegadores-alvo e selecionar formato por isTypeSupported.
MP4 é uma entrega de compatibilidade/conversão posterior. Mudar a extensão não converte o arquivo.
A tela compartilhada entra na composição de forma explícita; navegação pelos documentos, downloads
ou notas internas não são capturados automaticamente.

Manter uma saída de vídeo e uma de áudio estáveis durante toda a gravação. Entrada/saída de
participantes altera a composição e as conexões do mixer, sem acrescentar/remover tracks do
MediaStream que o MediaRecorder está gravando. A imagem pode mostrar placeholder ao sair um peer.
Silenciar/desligar continua respeitado. O mixer não deve reconectar áudio local às caixas de som
e provocar retorno; a reprodução remota e a composição são caminhos distintos.

### Confirmação e controle

- Aviso visível para todos: solicitada, gravando, pausada, finalizando, concluída ou interrompida.
- Só o responsável autorizado inicia/para. A proposta exige confirmação explícita de todos
  os participantes atuais, vinculada à sessão e à versão da lista de participantes.
- Novo participante ou retirada de confirmação suspende a gravação até resolver a nova condição;
  pode iniciar um novo segmento. Recusar gravação não bloqueia atendimento por chat.
- Um recorder ativo por atendimento, com lease/heartbeat no servidor e tomada de decisão
  serializada. Não permitir que duas abas produzam o mesmo arquivo silenciosamente.
- Guardar origem browser, ator gravador, instante do servidor e eventos. O arquivo enviado pelo
  browser é material não confiável; não é prova técnica de integridade de uma captura atestada.
- Persistir a política de uso/compartilhamento e a confirmação exibida no produto; isso não
  equivale a uma garantia genérica de conformidade para qualquer cenário comercial.

### Envio e finalização

MediaRecorder emite blocos periódicos; o intervalo não é garantia de frequência. Blocos
individuais podem não tocar sozinhos: apenas a combinação correta de uma gravação concluída
precisa ser reproduzível [8]. Não salvar cada timeslice como um vídeo independente.

A API ASP.NET Core receberá streams HTTP [9], com:

1. Create: autorização, quota, confirmações, lease e sessão de gravação do atendimento.
2. Append: sequência, tamanho máximo e hash de cada bloco; idempotência e rejeição de repetição
   divergente. Armazenar bytes em diretório privado por IDs gerados no servidor.
3. Complete: manifesto ordenado, quantidade de blocos e hash final; job persistido para montar,
   verificar tipo/container e duração plausível antes de publicar o arquivo como Ready.
4. Content/Download: revalidar acesso atual e oferecer streaming/range para reprodução [10].
5. Delete/Expire: aplicar política de retenção, liberar quota e manter só auditoria necessária.

Usar streaming com buffers limitados; não receber uma reunião inteira em byte[]/MemoryStream.
Cabeçalhos MIME e duração fornecidos pelo browser não são confiáveis. Validar integridade e
formato antes de servir o conteúdo. Avaliar ffprobe como processo isolado para inspecionar o
container sem transcodificar; o build/binário continua sujeito à revisão descrita em [5].

Quota por escritório, limite por arquivo/sessão, máximo de duração, rate limiting e contagem
de bytes devem ser aplicados no servidor, inclusive em envios concorrentes. Os números serão
definidos depois do spike; a reunião atual dura 30 minutos.

Fila persistida de finalização, tentativas idempotentes, cancelamento e coleta de uploads
abandonados. Falha de disco ou worker não derruba o chat. A gravação só aparece como disponível
após finalização íntegra; estados Interrupted/Failed nunca são apresentados como sucesso.

Ao encerrar a sala, parar a captura. Para permitir o último bloco, definir uma janela curta de
finalização (proposta: dois minutos) limitada à sessão/gravador já autorizados, sem permitir
iniciar outra gravação. Revogação de segurança bloqueia novos envios imediatamente.
Essa tolerância não atesta quando cada byte foi capturado pelo cliente e deve ser documentada.

### Histórico, reprodução e download

O gate da sala atual exige atendimento em andamento. Não reutilizá-lo literalmente para ler
uma gravação depois do fim, pois bloquearia o próprio histórico. Criar autorização histórica
específica com isolamento de escritório/empresa, identidade ativa e concessão atual de acesso.

Proposta inicial: gravação privada do escritório até publicação explícita para usuários
selecionados do cliente. Participar ao vivo não concede automaticamente assistir ou baixar.
Assistir e baixar podem ser permissões distintas; revogação vale em cada nova requisição,
inclusive de range. Um download já realizado gera uma cópia fora do controle do sistema.

Não usar wwwroot, links permanentes públicos nem o armazenamento do YouTube para reuniões
confidenciais. IDs da rota não são autorização. Content-Disposition, MIME validado, no-store
e X-Content-Type-Options devem ser definidos explicitamente; mutações com cookies exigem
proteção antiforgery. Um nome de arquivo enviado não pode determinar o caminho no disco.

### Contratos sugeridos, ainda não implementados

- Domain: AppointmentParticipant, ParticipantAdmission e AppointmentRecording com transições
  e eventos tipados. Consentimento/confirmação separado do convite.
- Application: Invite/Admit/RevokeParticipant, Start/Append/CompleteRecording,
  List/Read/DownloadRecording e IAppointmentRecordingStorage.
- Infrastructure: EF/migrations, armazenamento local privado, job persistido de finalização
  e adaptador futuro de armazenamento de objetos. Conteúdo não é BLOB no PostgreSQL.
- API: endpoints autorizados para os handlers e Streaming/FileStreamResult com range.
- Frontend: módulo de peers, módulo de composição/gravação e UI do histórico.

Separar responsabilidade de leitura histórica da autorização da sala ao vivo. Evitar um método
genérico que ignore encerramento mediante um booleano vindo do usuário.

## Custo e capacidade: cálculo, não benchmark

Para N pessoas em malha há N*(N-1)/2 pares; cada pessoa envia para N-1 peers. Com quatro pessoas
e uma hipótese de 1,5 Mb/s por fluxo, cada aparelho pode enviar cerca de 4,5 Mb/s e receber
outros 4,5 Mb/s, antes de overhead. O gravador ainda envia a gravação ao backend.
A implementação do navegador pode compartilhar trabalho interno de codificação; isso não
deve ser assumido como garantia de baixo consumo.

Se todos os fluxos passarem por TURN, o tráfego continua existindo no servidor. Para quatro
pessoas e essa hipótese, seriam até 18 Mb/s de saída de mídia agregada, antes de overhead e
gravação. Gravação no navegador não elimina custo de banda, disco ou processamento dos clientes.

Um arquivo composto a 1,5 Mb/s totais por 30 minutos equivale a aproximadamente 337,5 MB
decimais; 100 atendimentos seriam cerca de 33,75 GB, antes de réplicas, uploads temporários
e backups. Bitrate real é variável e esses valores não dimensionam uma VPS automaticamente.

O serviço de gravação Egress do LiveKit recomenda pelo menos 4 CPUs e 4 GB por instância [11].
Isso ajuda a justificar testar composição no desktop antes de adicionar outra carga ao servidor
que também poderá hospedar a IA. Não é comparação de desempenho equivalente nem garantia de
que nosso caminho consumirá menos recursos em todos os cenários.

## Limitações e critérios para trocar de abordagem

A aba gravadora precisa permanecer ativa e conectada. Suspensão do computador, fechamento,
falha de navegador, falta de disco ou upload podem interromper a gravação. Uma coleção parcial
de blocos não garante arquivo recuperável. Manter retries limitados e estado Interrupted,
com possibilidade de download de material recuperado somente após validação.

Não usar esta primeira versão como promessa de gravação contínua independente do atendente.
Se esse requisito for essencial, adotar gravação em serviço no servidor, por um adaptador
de mídia comprovado ou infraestrutura própria especializada. Decidir por medição e requisitos.

Escalar além do limite validado, suportar muitos celulares, gravação independente da aba,
alta disponibilidade ou múltiplas instâncias demanda SFU/coordenação e novo teste de capacidade.
O state registry atual é de uma instância; um backplane de chat não resolve isso sozinho.

## Prova de viabilidade incluída

tests/browser/recording-spike.test.cjs usa Chrome com APIs reais, canvas 640x360, duas fontes
sintéticas de áudio (440 e 880 Hz), mixer e MediaRecorder. Concatena os blocos, verifica
assinatura WebM, dimensões e avanço de reprodução e mede a presença dos dois tons na mídia
decodificada. Usa o Playwright já fixado no projeto e não instala biblioteca de mídia nova.

Executar: npm ci --prefix tests/browser e npm test --prefix tests/browser
(requer Chrome/CHROME_BIN e suporte a execução de browser no ambiente).
O CI executa também o teste WebRTC existente, separado deste spike.

O spike demonstra somente composição/gravação/reprodução sintéticas no Chrome. Não implementa
convites, quatro pessoas reais, endpoints .NET de upload, histórico, confirmação ou validação
de arquivo no servidor. Não é benchmark nem homologação Windows/Android, SFU ou Internet.
As funcionalidades existentes da aplicação não foram modificadas por este estudo.

## Entregas propostas e ordem

1. Participantes/convites/admissão e permissões, com migrations e testes dos gates comuns.
   Enquanto o vídeo de grupo não existir, mostrar esse limite explicitamente na sala.
2. Grupo pequeno: lista de peers, negociação determinística e testes de dois integrantes
   do mesmo lado. Liberar com feature flag só depois de validar quatro aparelhos.
3. Gravação: confirmação, recorder desktop, upload em blocos, quota e finalização.
   Validar reprodução e ambos os áudios com a chamada real; falha não impede chat/vídeo.
4. Histórico/reprodução/download, publicação por usuário, retenção e backup/restauração.
5. Medir CPU/RAM/banda com IA ligada/desligada e uma/duas salas. Decidir se mantém a malha,
   separa workers/armazenamento/IA ou adota SFU com licença comercialmente compatível.

## Aceitação antes de habilitar a evolução

- Contatos de outra empresa, membros sem carteira, convite revogado e troca de IDs não entram.
- Participante convidado só acessa chat/documentos já autorizados; arquivo interno não vaza.
- Dois integrantes do mesmo lado recebem mídia e reconexão não duplica identidade ou pares.
- Convites simultâneos não ultrapassam capacidade; encerramento remove todos os participantes.
- Gravação contém áudio dos dois lados, respeita mudo e tela e informa estado real para todos.
- Entrada tardia, confirmação recusada, revogação e captura encerrada são exercitadas.
- Reenvio de bloco é idempotente; bloco fora de ordem, hash divergente, tamanho excedido,
  disco cheio, interrupção e reinício do worker não produzem Ready falso.
- Histórico funciona após o horário sem liberar gravação para outro cliente ou usuário revogado.
- Reprodução por range, download negado e publicação/revogação são testados separadamente.
- Capturas e arquivos temporários são liberados; restauração inclui metadados e mídia.
- Windows/Chrome ou Edge gravador e Android participante são homologados; outros navegadores
  recebem fallback claro, sem promessa universal de codec ou gravação em segundo plano.

## Fontes primárias consultadas em 15/11/2026

[1] https://github.com/dotnet/aspnetcore/blob/main/LICENSE.txt
[2] https://github.com/livekit/livekit/blob/master/LICENSE
[3] https://github.com/sipsorcery-org/sipsorcery
[4] https://github.com/sipsorcery-org/sipsorcery/blob/master/LICENSE.md
[5] https://www.ffmpeg.org/legal.html
[6] https://www.w3.org/TR/mediacapture-fromelement/
[7] https://www.w3.org/TR/webaudio/
[8] https://www.w3.org/TR/mediastream-recording/
[9] https://learn.microsoft.com/aspnet/core/mvc/models/file-uploads?view=aspnetcore-10.0
[10] https://learn.microsoft.com/dotnet/api/microsoft.aspnetcore.mvc.fileresult.enablerangeprocessing?view=aspnetcore-10.0
[11] https://docs.livekit.io/transport/self-hosting/egress/
