# Segurança e dados reais

## Estado atual

Esta versão é uma fundação de desenvolvimento. Use somente dados fictícios.

## Controles presentes na implementação .NET

- ASP.NET Core Identity com hash de senha provido pela plataforma;
- senha forte, usuário único por e-mail e bloqueio após cinco falhas;
- recuperação com resposta não enumerável, token de 30 minutos e uso único após redefinição;
- revogação das sessões anteriores e comando emergencial restrito ao shell do servidor;
- eventos acrescentáveis de solicitação e conclusão sem armazenar senha ou token;
- chaves do Data Protection persistidas fora da imagem do contêiner;
- cookie de sessão `HttpOnly`, `SameSite=Strict` e uso de `Secure` sob HTTPS;
- claims de membro, escritório e papel emitidas no servidor;
- políticas de autorização e isolamento por escritório/atribuição no domínio;
- convite externo de uso único com somente o hash SHA-256 persistido;
- MFA TOTP obrigatório e códigos de recuperação para contatos externos;
- QR Code TOTP gerado localmente, sem transmitir a chave a terceiros;
- login por código de recuperação de uso único;
- regeneração de códigos e troca do autenticador protegidas por senha e TOTP atual;
- revogação do acesso ao portal e renovação do security stamp durante a troca do autenticador;
- respostas com chave, QR Code ou códigos marcadas como `no-store`;
- política de portal baseada em claims de cliente e contato emitidas no servidor;
- teste integrado de bloqueio antes do MFA e de separação entre portal e rotas internas;
- abertura de solicitações externas com cliente e contato derivados somente das claims;
- revalidação do contato ativo antes de listar ou criar solicitações;
- triagem interna condicionada ao escritório, atribuição ao cliente e papel diferente de consulta;
- histórico de solicitação identifica o tipo e o ID do ator sem aceitar identidade do navegador;
- comentários e decisões de aprovação são acrescentáveis e protegidos contra edição ou exclusão;
- aprovação pendente bloqueia o encerramento unilateral da solicitação pela equipe;
- decisão externa revalida o contato ativo e o vínculo da solicitação com o cliente das claims;
- documentos usam chaves internas aleatórias, nunca o nome fornecido pelo usuário como caminho;
- upload limitado a 10 MB com validação de extensão, MIME declarado e assinatura PDF, PNG ou JPEG;
- versões e histórico dos documentos são acrescentáveis e protegidos contra edição ou exclusão;
- download revalida escritório, atribuição, cliente, contato ativo e versão liberada ao portal;
- arquivos de desenvolvimento ficam em volume Docker separado, fora da imagem da aplicação;
- lotes reutilizam a autorização por cliente e contato, o limite individual de 10 MB, SHA-256 e
  idempotência; a soma declarada é limitada a 50 MB e cada item é persistido separadamente;
- itens enfileirados permanecem no PostgreSQL após reinício; advisory lock por arquivo impede que
  múltiplas réplicas iniciem a mesma análise simultaneamente e é liberado com a conexão;
- falhas anteriores ao adaptador persistem somente um resumo fixo sanitizado; caminho físico,
  exceção bruta e conteúdo do arquivo não entram no dashboard;
- a pesquisa de arquivos recebe somente nome, cliente, formato, leiaute, categoria e sinônimos
  predefinidos; SHA-256, achados, chaves fiscais, pessoas, contas, valores e transações ficam fora;
- a fila operacional deriva os clientes acessíveis do membro autenticado e a retomada revalida
  escritório, atribuição e propriedade do arquivo;
- alertas de tempo da fila são calculados somente sobre clientes acessíveis, não aparecem em health
  checks públicos e não provocam reprocessamento automático;
- notificações de eventos do cliente são destinadas aos membros atribuídos; menções têm destinatário
  individual autorizado, inclusive administrador sem atribuição; a leitura exige o destinatário ativo;
- registros de notificação não duplicam comentário, descrição de solicitação ou nome de arquivo;
- menções exigem destinatário ativo e autorizado para o cliente, e seus metadados são removidos dos
  snapshots do portal;
- painel e filas reutilizam o isolamento por escritório, papel e atribuição do usuário autenticado;
- antiforgery nos formulários Razor Pages;
- UUID nas URLs e auditoria das ações centrais;
- nenhum token de integração armazenado.

Esses controles não bastam para produção. O MFA da equipe, HTTPS obrigatório na borda e a lista de
portões abaixo permanecem vinculantes.

## Matriz de isolamento automatizada

Revisão da v0.2 em 27/11/2026, issue #5. A tabela identifica o escopo usado pela aplicação e as verificações dos limites entre atores. Os testes usam dados fictícios. O aceite manual está no [registro da versão](validation-v0.2.md).

| Superfície | Escopo do portal | Escopo da equipe | Evidência negativa principal |
| --- | --- | --- | --- |
| Autenticação e rotas | `ClientId` e `ContactId` emitidos nas claims | `OfficeId`, membro e papel emitidos nas claims | `PortalAuthenticationFlowTests` |
| Clientes e onboarding | não recebe identificador de outro cliente | escritório e atribuição no domínio | `ClientRegistrationTests`, `OnboardingTests` e `VerticalFlowTests` cobrem papel, escritório e atribuição |
| Solicitações, comentários e aprovações | contato ativo e cliente das claims | escritório, atribuição e papel | `PortalAuthenticationFlowTests` cobre escopo da listagem, comentário e decisão de aprovação. A recusa para contato ativo de outra empresa preserva estado, atividades e notificações | em solicitações | destinatário interno omitido dos snapshots | destinatário ativo, mesmo escritório e acesso ao cliente | `VerticalFlowTests`: destinatário sem acesso, inativo, externo, inexistente e auto-menção; recusas sem efeitos persistidos |
| Documentos e versões | cliente das claims e versão autorizada/entregue | escritório, atribuição e papel | `ClientDocumentFlowTests`, `ClientDocumentTests` e `OfficeDocumentWebFlowTests` cobrem acesso às versões, vínculo com solicitação e download |
| Arquivos empresariais | cliente e contato ativo das claims | escritório e atribuição | `BusinessFileFlowTests` cobre contato, listagem, envio em lote, reanálise e download no escopo do cliente |
| Relações entre arquivos | somente arquivos do mesmo cliente | somente arquivos do mesmo cliente e escritório | `BusinessFileRelationTests` separa referências iguais entre clientes e entre escritórios; o controle positivo verifica a relação nos dois sentidos |
| Atendimento | cliente e contato ativo; vínculos do mesmo cliente | escritório, atribuição e permissão de alteração | `SupportConversationFlowTests` |
| Notificações | não expostas como fila interna | lista e contagem pela carteira vigente; leitura individual pelo destinatário ativo do mesmo escritório | `InternalNotificationTests` cobre leitor e escritório; `VerticalFlowTests` confere destinatário, cliente, escritório e contagem de leitura |
| Pesquisa global | não disponível no portal nesta versão | `SearchScope` com escritório e clientes acessíveis | `GlobalSearchTests` verifica a carteira do ator e o filtro do índice com dados de outra carteira e outro escritório |

Todo novo módulo que exponha dados por cliente deve declarar a origem do escopo e acrescentar um
teste negativo contra outro cliente e, quando aplicável, outro escritório. A matriz registra
evidência da implementação; ela não substitui análise de ameaças, teste externo ou os portões para
dados reais.

## Portões obrigatórios antes de dados reais

1. autenticação multifator obrigatória também para a equipe;
2. cofre de segredos e rotação de credenciais;
3. armazenamento definitivo, varredura antimalware, backup criptografado e restauração testada;
4. observabilidade e alertas;
5. política LGPD, retenção e resposta a incidentes;
6. análise de ameaças e teste de isolamento;
7. homologação dos conectores;
8. contrato de tratamento de dados com fornecedores;
9. infraestrutura de produção revisada;
10. teste de recuperação e continuidade operacional.

## Integrações

Credenciais OAuth, certificados e tokens não poderão ser gravados em `non_secret_settings`. O campo aceita somente identificadores e preferências sem segredo. A implementação de cada conector deverá usar um armazenamento próprio protegido e registrar somente metadados na auditoria.



## Gestão inicial da equipe

A área Equipe exige identidade interna e papel Admin, além de revalidação do membro ativo no banco.
Cadastro, listagem, reemissão e atribuição derivam o escritório do ator. O cadastro usa transação
para identidade, membro e auditoria. Não há senha inicial compartilhada; o link de primeira senha
usa o provedor Identity de 30 minutos e perde validade após uso. A reemissão invalida o link anterior
e só atende contas sem senha. A auditoria guarda identificadores e perfil, sem token, nome ou e-mail.

`OfficeTeamFlowTests` cobre antiforgery, usuário não administrador, administrador inativo,
destinatários de outro escritório, cliente alheio, duplicidade, primeira senha e acesso por atribuição.
Desativação, reativação, alteração de perfil e revogação são auditadas e invalidam sessões e tokens
anteriores. Conta interna inativa não passa pela confirmação de conta no login, inclusive após
recuperação de senha. O último administrador ativo com identidade ativada é protegido com trava
transacional por escritório. Atribuições encerradas não são apagadas ou sobrescritas.
MFA interno permanece pendente.


## Sala de atendimento virtual

- A policy AppointmentRoom mantém a habilitação do portal e os identificadores da identidade.
- Apenas o contato solicitante e o atendente designado entram, com vínculo ativo, carteira,
  admissão e horário válidos. O encerramento e a expiração bloqueiam a sala.
- Cada GET, download e envio revalida o acesso; a admissão não substitui autorização atual.
- A trava por agendamento serializa envio e encerramento. Repetir um recibo de envio não
  permite contornar o bloqueio de uma sala encerrada.
- A conversa é obtida do agendamento, e o envio ao vivo rejeita troca de cliente/conversa.
- Documentos reutilizam isolamento e autorização por versão; versões internas não são
  disponibilizadas ao cliente por participar da sala. Nenhum arquivo é copiado ou entregue.
- Respostas autenticadas continuam no-store. A atualização da sala remove o conteúdo após
  bloqueio informado pelo servidor; uma página offline não pode concluir operações novas.
- Mensagens e documentos nas áreas comuns continuam sujeitos às permissões originais,
  independentemente do horário. Não há vídeo, convite externo nem gravação neste incremento.


## Mídia da sala

- Vídeo vem desativado. A ativação exige origem HTTPS pública, URL TURN e segredo compartilhado
  de pelo menos 32 caracteres; configuração incompleta impede o início do aplicativo.
- A sinalização usa um hub dedicado, policy AppointmentRoom, restrição de Origin e revalidação
  do security stamp. Em cada sinal, remetente e destinatário precisam continuar autorizados.
- A sala aceita os dois papéis esperados, com um dispositivo/aba por lado. Conexões de outras
  salas não recebem SDP/candidatos. Mensagens e taxa de sinais têm limites.
- Credenciais TURN são temporárias, expiram com o horário e não carregam identificadores pessoais
  ou de clientes. O segredo compartilhado nunca é retornado. O relay recebe mídia WebRTC cifrada.
- SDP/candidatos e credenciais não são gravados no banco, no histórico ou nos logs de aplicação.
  Configure retenção e limites do próprio serviço TURN separadamente. Não há gravação de mídia.
- O servidor verifica sessões ativas periodicamente, sem depender apenas do heartbeat do cliente.
  Revogação e encerramento são notificados; os clientes fecham a conexão e param as capturas.
  Erro inesperado na verificação encerra as sessões acompanhadas pelo coordenador.
- Perda de sinalização detectada pelo navegador interrompe a captura; não se mantém mídia
  intencionalmente conectada sem o canal autorizado. A interface libera dispositivos também ao sair,
  navegar ou fechar a sala. Reentrada precisa de autorização atual.
- O estado de sinalização é local à instância e não é uma autorização por si só. Este incremento
  suporta uma instância do aplicativo; múltiplas réplicas exigem coordenação distribuída específica.


## Perfil opcional de homologação

- ReverseProxy vem desativado. Quando habilitado, só o IP exato de KnownProxy é aceito, com
  um salto e simetria entre X-Forwarded-For/Proto; não se confia em toda a rede por padrão.
- O overlay HTTPS remove a porta publicada de web e limita o Host. O healthcheck usa o Host
  configurado; headers de proxies desconhecidos não promovem a requisição a HTTPS.
- O gerador cria .env.video em modo 600 com segredo aleatório e vídeo false, preservando
  arquivos existentes. Leitura recusa permissões expostas, symlinks e conteúdo inesperado.
- A checagem do Compose captura a saída sem publicá-la e compara inclusive segredo, proxy
  e estado do vídeo; diferenças causadas por variáveis exportadas são recusadas.
- Diagnóstico de rede exige --network e acesso administrativo ao arquivo protegido. Emite
  credencial TURN de um minuto, verifica a integridade e libera a alocação; não envia mídia.
- O perfil TURN usa arquivo temporário protegido, sem CLI/admin ativados, quotas e bloqueio
  de peers privados/loopback/multicast. O relay TLS não é fornecido por este perfil UDP/TCP.
- Sem ativação ou provisionamento automático. O estado do Caddy e a configuração privada
  ficam fora das cópias atuais de banco/documentos/chaves e precisam de política operacional.


## Teste local de vídeo

- LocalTesting é opt-in nos overlays de teste, somente em Development. Aceita origem canônica
  loopback HTTP/HTTPS ou IPv4 privado RFC 1918 com HTTPS. Recusa HTTP privado, DNS público,
  IP público, parâmetros/caminhos e qualquer outro ambiente.
- O overlay localhost publica web em 127.0.0.1 e limita Host a localhost. O overlay HTTPS LAN
  mantém web sem porta publicada, usa proxy de IP confiável e CA instalada nos aparelhos.
  Nenhum dos perfis desabilita a detecção de contexto seguro do navegador.
- ICE direto, sem STUN/TURN, fica restrito a esse modo de teste. O padrão de produção mantém relay
  e credenciais temporárias. A flag não substitui identidade, admissão ou autorização atual.
- Teste automatizado em duas sessões no computador não comprova dispositivos físicos ou redes
  externas. O modo LAN direto não garante conectividade com isolamento de clientes/VPN/firewall.


## Convidados na sala de atendimento

- Só o responsável designado convida/admite/revoga; administrador convidado não assume moderação.
- Aceite é do próprio ator e não substitui admissão individual ou carteira/contato ativo.
- Máximo de dois convites ativos além das pessoas principais; trava do agendamento, índices
  únicos e operação idempotente evitam duplicidade e excesso por concorrência.
- Cada página, envio e download usa o gate comum atualizado. O vídeo rejeita convidados no
  servidor e a interface não inicia captura. Encerramento/revogação não é contornado por recibo.
- Dados históricos do convite ficam preservados, sem identidade de sessão/SDP/ICE na auditoria.
- A página do convidado mostra somente seus convites; candidatos e controle são exclusivos do
  responsável, com contatos da empresa e integrantes elegíveis do mesmo escritório.
