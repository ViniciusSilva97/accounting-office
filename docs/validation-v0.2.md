# Homologação funcional da v0.2

**Preparado em:** 31 de outubro de 2026  
**Estado:** homologação manual aprovada por relato do responsável em 3 de novembro de 2026  
**Base de referência:** PRs #79, #81 e #83 integradas; main `2e175011558c23207f118c2339617b9306f93d46`.
O SHA exato do checkout local não foi coletado durante a execução.

## Fechamento técnico da #5 — 27/11/2026

A revisão das dez superfícies está na [matriz de isolamento](security.md#matriz-de-isolamento-automatizada). A regressão de aprovação confirma que a recusa preserva a pendência, o histórico e as notificações; em seguida, o contato autorizado consegue decidir. A regressão de relações fiscais verifica separadamente cliente e escritório. A evidência automatizada complementa o aceite H01–H16 e E01–E08 registrado em novembro. Os aceites de implantação e recorrência da v0.3 continuam nas #204 e #195.

## Preparação

- usar ambiente Docker de desenvolvimento e somente dados fictícios;
- registrar o SHA testado, data, navegador e responsável;
- para repetir a validação técnica, seguir o [procedimento local](local-validation.md) com build Release, testes em PostgreSQL, cobertura mínima de 85% e imagem Docker;
- preparar dois clientes com contatos distintos e sessões separadas de escritório e portal;
- para menções, cadastrar um Analista em Equipe, copiar o link e definir a senha em janela anônima;
- atribuir um cliente ao Analista pela mesma área e testar o acesso antes/depois da atribuição;
- conferir que a reemissão invalida o link anterior e que o link usado não funciona novamente;
- não compartilhar senhas; o administrador não escolhe a senha do colaborador;
- preservar o banco de desenvolvimento; não apagar volumes para realizar este roteiro.

Após atualizar o checkout, executar `docker compose up --build -d`. Para atualizar os termos dos
arquivos existentes, executar `docker compose run --rm web rebuild-search-index`.

## Cenários de aceite

Os cenários H01–H16 e E01–E08 foram declarados aprovados por Vinicius ao confirmar que testou todo o roteiro. Este registro é aceite do responsável, não uma alegação de execução integral pelo agente.

| ID | Ação | Resultado esperado |
| --- | --- | --- |
| H01 | Entrar pelo convite, configurar MFA e acessar o portal | acesso somente ao cliente do contato; convite não pode ser reutilizado |
| H02 | Abrir solicitação, triar, comentar, pedir aprovação e responder pelo cliente | autoria e histórico preservados; aprovação pendente impede encerramento |
| H03 | Enviar documento, adicionar versão, concluir análise e entregar | cliente recebe a versão liberada; versões internas permanecem ocultas |
| H04 | Vincular e desvincular documento da solicitação | navegação funciona nos dois sentidos; desvincular preserva arquivo e histórico |
| H05 | Comentar escolhendo outro colega autorizado | uma notificação chega ao destinatário; histórico interno identifica a menção |
| H06 | Consultar a solicitação pelo portal após H05 | comentário visível; destinatário interno ausente da resposta e da interface |
| H07 | Comentar sem escolher colega | comentário funciona sem notificação de menção |
| H08 | Abrir atendimento, responder, encerrar e reabrir | estados e mensagens corretos nos dois portais; histórico preservado |
| H09 | Enviar lote misto fictício com arquivo suportado, repetido e inválido | resultado individual; falha de um item não interrompe os demais; original preservado |
| H10 | Abrir a fila e retomar um item com falha controlada | autorização revalidada; histórico de tentativas preservado; nenhuma duplicação do original |
| H11 | Conferir alertas de fila em fixture controlada | Queued acima de 10 min ou Processing acima de 30 min indica possível paralisação; alerta não reprocessa nem afeta readiness |
| H12 | Pesquisar clientes, solicitações, documentos e formatos de arquivo | resultados limitados ao acesso; links corretos; conteúdo bruto não pesquisável |
| H13 | Parar temporariamente Meilisearch no ambiente fictício e restaurá-lo | busca informa indisponibilidade; fluxos principais continuam; busca volta após restauração |
| H14 | Conferir painéis e notificações em sessões distintas | contadores coerentes e leitura individual |
| H15 | Abrir rotas de outro cliente e rotas internas usando o portal | acesso recusado, sem revelar conteúdo de outra empresa |
| H16 | Repetir fluxos principais em celular e desktop | formulários, seleção de colega, tabelas e mensagens utilizáveis |

Para H13: `docker compose stop meilisearch`, testar, e restaurar imediatamente com
`docker compose start meilisearch`. Os cenários de falha e tempo exigem fixtures controladas;
não adulterar arquivos originais nem estados de clientes reais.

## Registro da execução

Para cada cenário, registrar: ID, SHA, data, executor, resultado (aprovado/reprovado/bloqueado),
evidência sanitizada e issue de correção quando houver. Não incluir senhas, tokens, QR Codes,
códigos de recuperação ou dados reais nas evidências.

A revisão automatizada de menções cobre: auto-menção, destinatário sem acesso, de outro escritório,
inativo ou inexistente; seleção por ator não autorizado; nenhuma atividade/notificação persistida
nas recusas; persistência da menção autorizada e ocultação no painel do portal.
A matriz geral de isolamento permanece em [segurança](security.md).

## Condição de fechamento

- CI aprovada no commit integrado;
- cenários aplicáveis executados e evidências registradas;
- falhas impeditivas corrigidas e retestadas;
- pendências não impeditivas registradas explicitamente;
- documentação e issue principal da v0.2 conciliadas com as entregas.

Fechar funcionalmente a v0.2 não libera produção ou dados reais. Os portões de
[segurança](security.md) continuam independentes.

## Complemento de equipe — aprovado pelo responsável

| ID | Ação | Resultado esperado |
| --- | --- | --- |
| E01 | Trocar Analista por Consulta com sessão aberta | sessão anterior invalidada; após login, consulta permitida e comentário recusado |
| E02 | Remover atribuição de cliente | sessão invalidada; após login, cliente ausente e acesso direto recusado |
| E03 | Atribuir novamente | acesso volta; atribuição anterior permanece encerrada |
| E04 | Desativar colaborador | sessão invalidada; novo login recusado |
| E05 | Redefinir senha enquanto inativo | login continua recusado |
| E06 | Reativar colaborador | login volta; atribuições mantidas conforme aviso da tela |
| E07 | Tentar remover o último administrador ativado | operação recusada; convite pendente não conta como substituto |
| E08 | Alterar o próprio perfil com outro administrador ativado | sessão própria invalidada e novo login respeita o perfil |

Revisar os responsáveis por tarefas e solicitações separadamente; não há transferência automática.

## Evidência e limites do aceite

Em 3 de novembro de 2026, Vinicius confirmou no acompanhamento do projeto: “Já testei tudo”,
após relatar sucesso dos testes, inclusive reconhecimento de XML de uma operação verdadeira.
Não foram copiados o XML ou seus dados para o repositório. Reconhecimento não comprova assinatura,
autorização na SEFAZ ou validade fiscal.

O agente verificou no Chrome/local Docker: pesquisa por solicitação, carregamento dos painéis e
documentos, reabertura/encerramento do atendimento de teste e seu histórico no portal, visualização
de NF-e fictícia, ausência de reanálise no portal e bloqueio das rotas internas de equipe, painel e
documentos para contato externo. Upload, aprovação e isolamento entre empresas têm aceite pelo
relato do responsável, sem evidência independente coletada pelo agente.

Ajustes encontrados: retorno adequado na página de acesso negado, nome do responsável em vez de
UUID e apresentação de horários no fuso do escritório. A validação dessas correções é separada
do aceite anterior. Produção e dados reais continuam sujeitos aos portões de segurança.


## Chat ao vivo — confirmação de 5 de novembro de 2026

O responsável testou escritório no computador e cliente no celular por Wi-Fi. Inicialmente as
mensagens chegavam ao cliente, mas a resposta falhava. Após o fallback de UUID para LAN HTTP
(commit `b1436e1`, PR #90), confirmou: **“Agora deu certo”**. Registro baseado no relato do
responsável, sem inspeção direta do aparelho pelo agente. PR #90 integrada à main após CI verde.
Esse aceite não abrange instalação física/PWA, Web Push real nem o controle de leitura da #91.
