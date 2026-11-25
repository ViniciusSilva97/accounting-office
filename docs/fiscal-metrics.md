# Indicadores da carteira fiscal

Primeira consulta de indicadores da [#181](https://github.com/ViniciusSilva97/accounting-office/issues/181),
acompanhada na [#208](https://github.com/ViniciusSilva97/accounting-office/issues/208).
Decisão: [ADR0034](decisions/0034-read-only-fiscal-metrics.md).

## Consultar

Abra **Carteira fiscal → Indicadores da carteira**. Selecione a competência mensal. A página
mostra o instante da consulta e o fuso do escritório. O botão **Ver rotinas da competência**
permite conferir os registros na carteira existente. Não há ação de alteração nessa tela.

É uma consulta da carteira e do estado atuais para a competência selecionada. Não reconstitui
a carteira do passado nem avalia o atraso como se hoje fosse o último dia daquele mês.
O mês padrão vem do dia atual do escritório, inclusive na virada de mês em UTC.

## Definições

| Indicador | Definição |
| --- | --- |
| Clientes acompanhados | Clientes autorizados com rotina na competência, mais ativos/onboarding sem rotina |
| Não iniciadas | Clientes ativos/onboarding autorizados sem rotina naquela competência |
| Iniciadas | Rotinas existentes, abertas ou concluídas |
| Concluídas | Rotinas com todas as etapas concluídas, liberadas para processamento externo |
| Em aberto | Iniciadas menos concluídas |
| Conclusão entre iniciadas | Concluídas divididas por iniciadas; sem iniciadas, mostra ausência de base |
| Abertas em atraso | Rotinas abertas com prazo interno anterior ao dia atual do escritório |
| Abertas com prazo hoje | Rotinas abertas cujo prazo interno é hoje no escritório |
| Abertas sem prazo | Rotinas abertas sem DueDate |
| Abertas sem responsável | Rotinas abertas sem AssigneeId |

Clientes suspensos/encerrados sem rotina não entram como trabalho não iniciado. Se já possuem
rotina naquela competência, o registro permanece acompanhado. Uma rotina de outro mês não é
contada como iniciada no mês selecionado. As contagens seguem a carteira fiscal existente,
com a carteira atual do cliente, sem inferir vigência histórica por data de início do serviço.

Os números de atraso, hoje, sem prazo e sem responsável podem se sobrepor; não devem ser somados
como categorias exclusivas. Não iniciadas + iniciadas = clientes acompanhados; abertas + concluídas
= iniciadas. Uma rotina concluída não aparece como atrasada só porque o seu prazo ficou no passado:
sem evidência própria, não se presume se aquela liberação ocorreu a tempo.

## Distribuição e permissões

A distribuição mostra quantidade de competências por responsável, incluindo Sem responsável.
Ordena por abertas decrescente, nome e ID, com até 50 grupos por página. Os totais gerais incluem
todos os grupos, mesmo quando outra página é consultada. Nomes de membros inativos permanecem
identificados; responsável de escopo indisponível não expõe nome de outro escritório.

Esses números não medem horas trabalhadas, qualidade, produtividade individual ou capacidade
livre. Também não representam apuração/transmissão oficial. Não há ranking ou ação automática.

Administradores consultam seu escritório; demais membros precisam da atribuição ativa ao cliente.
Perfil Consulta pode ler. O serviço consulta identidade atual sem tracking, e o próprio SQL aplica
escritório, ator ativo, perfil atual e carteira antes de agregar. Portal externo e outro escritório
não recebem contagens ou nomes da carteira interna. Sessão antiga não amplia autorização vigente.
A página usa NoStore e aceita somente competência/página válidas.

## Teste dirigido

1. Em uma competência de teste, mantenha rotinas abertas com prazo de ontem, hoje e sem prazo.
   Confira atraso/hoje/sem prazo e a atribuição de responsáveis.
2. Conclua uma rotina cujo prazo já passou: ela conta como concluída, sem continuar no atraso aberto.
3. Compare com cliente ativo sem rotina e com cliente suspenso/encerrado sem rotina. Somente o
   primeiro aparece como não iniciado; se o segundo tiver rotina, seu registro continua contado.
4. Consulte como membro com carteira restrita e como Consulta. Revogue a atribuição e consulte
   novamente; os registros revogados não devem continuar nas contagens.
5. Escolha competência vazia: a proporção sem base deve aparecer sem divisão por zero. Confira a
   distribuição em outra página quando houver mais de 50 responsáveis, sem mudar o total geral.

Os testes automatizados usam PostgreSQL real para contagens, autorização, fuso, paginação,
HTTP/XSS/NoStore e ausência de alteração de progresso, prazos e auditoria. Não equivalem à
homologação manual do operador, que continua separada.

## Implementação e validação

IFiscalMetricsQuery é contrato Application, implementado por FiscalMetricsQuery em Infrastructure.
Uma consulta agrega no PostgreSQL antes de materializar: LEFT JOIN por competência mantém os
clientes elegíveis sem rotina, e Any de atribuição evita duplicação. Uma única agregação oferece
um recorte consistente das rotinas. A memória recebe somente grupos agregados por responsável;
totais, ordenação determinística e paginação de 50 desses grupos são derivados do mesmo resultado.
Não se materializam todas as rotinas ou documentos dos clientes para contar.

Consulta usa IApplicationClock e OfficeTimeZoneResolver; não grava estados inferidos, auditoria,
progresso ou metas. Não há migration, pacote, worker, flag ou alteração de armazenamento/backup,
Docker ou mídia. A validação pertinente é build e testes locais de aplicação/HTTP/PostgreSQL,
cobertura >=85% e guard async, conforme política de CI manual. Docker não está disponível no
executor; a imagem não foi construída nesta entrega. Recuperação de mídia não foi modificada.

Esta consulta continua independente do SLA #204/PR #205 e não produz métricas agregadas de
cumprimento. A recuperação nativa do SLA é documentada em native-recovery-validation.md;
construção da imagem e homologação de containers permanecem como aceites próprios. Comandos de operação
Docker continuam iguais. Indicadores de horas/capacidade, SLA agregado, homologação e fechamento
da #181/v0.3 seguem separados; não presumir liberação para produção.
