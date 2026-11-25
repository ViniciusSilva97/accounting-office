# SLA de liberação fiscal

Primeira fatia de SLA da [#181](https://github.com/ViniciusSilva97/accounting-office/issues/181),
acompanhada na [#204](https://github.com/ViniciusSilva97/accounting-office/issues/204).
Decisão: [ADR0033](decisions/0033-explicit-fiscal-release-sla.md).

## Registrar e acompanhar

Na **Rotina fiscal** de uma competência já iniciada, abra **SLA de liberação**. Informe a data,
a hora e a justificativa do compromisso combinado com o escritório. Confira o fuso indicado e
use **Salvar SLA**. O prazo é opcional; o sistema não presume um compromisso para competências
antigas nem usa o horário de migração como horário de liberação.

A data/hora é informada com precisão de minuto e convertida para UTC pelo fuso do escritório.
O limite é inclusivo e exato: um compromisso de 17:00 permite liberar até 17:00:00; 17:00:01
já é posterior ao prazo. Horários locais inexistentes ou ambíguos por mudança de horário de
verão são recusados; escolha outro horário. Se o fuso mudar enquanto o formulário estiver
aberto, consulte novamente antes de salvar. Histórico mantém o fuso original de cada versão.

A situação apresentada é:

- **Em prazo**: compromisso ativo ainda não ultrapassado e competência não liberada.
- **Em atraso**: compromisso ativo ultrapassado e competência não liberada.
- **Cumprido**: liberação registrada até o limite acordado, inclusive.
- **Descumprido**: liberação registrada depois do limite.
- **Cancelado**: compromisso dispensado explicitamente com justificativa, sem resultado de cumprimento.

O resultado é gravado com autor e instante na mesma transação que libera a rotina. Uma recusa
por dependência, pendência ou revisor não gera um resultado de liberação. Uma falha técnica não
pode avançar apenas a rotina ou apenas o SLA; repita em uma nova requisição após conferir o estado.
Depois de liberar, o compromisso e o resultado ficam preservados. Ajustar o relógio em consultas
posteriores não muda o resultado registrado; o instante da liberação vem do relógio do servidor.

## Alterar, cancelar e reativar

Antes de liberar a rotina, a equipe autorizada pode rever o compromisso com justificativa.
A versão de controle recusa edição desatualizada; consulte a página atual e confira o histórico
antes de repetir. Reenviar exatamente uma operação já aplicada não acrescenta outra versão.
Salvar o mesmo prazo/fuso ativo também não gera alteração.

**Cancelar SLA** exige justificativa e conserva os registros. Para retomar o acompanhamento,
abra o compromisso cancelado e salve uma nova configuração justificada; isso cria outra versão,
preservando a dispensa anterior. Se a competência for liberada com o compromisso cancelado,
a situação continua Cancelado, sem fabricar um resultado de cumprimento.

O histórico mostra as últimas 20 alterações em ordem de versão, mesmo com horários iguais ou
relógio ajustado para trás. Mantém autor, motivo, prazo/fuso anterior e posterior, cancelamento e
resultado. Todas as versões anteriores permanecem armazenadas na auditoria, sem exclusão física.

## Permissões e escopo

Administradores acessam seu escritório; demais membros precisam de carteira ativa para o cliente.
Perfil Consulta lê o acompanhamento/histórico, sem alterar. O backend revalida acesso, perfil e
estado depois de esperar a trava fiscal, inclusive com uma sessão/página antiga. Portal externo,
outros clientes e outros escritórios não recebem acesso ao SLA interno.

SLA é compromisso operacional informado pela equipe. O prazo interno diário DueDate continua
como planejamento da carteira; esta fatia não o reescreve nem cria um compromisso a partir dele.
Também não calcula prazo legal, dias úteis ou feriados, não suspende o relógio por pendência e não
herda metas da recorrência. Não altera os três passos, dependências, revisores, evidências ou
progresso. Atraso informa o acompanhamento; ele não impede nem autoriza a liberação por si só.
Indicadores agregados, notificações de SLA e políticas automáticas ficam em incrementos próprios.

Registrar liberação continua sendo preparação para processamento externo, sem comprovar
apuração, transmissão ou entrega oficial. A justificativa permite registrar a revisão de um
compromisso, inclusive passado; a auditoria preserva o prazo anterior para conferência profissional.

## Teste dirigido com dados fictícios

1. Inicie uma competência de teste e registre um compromisso futuro, com motivo. Confira
   Em prazo, o fuso e a versão inicial; reenvie o formulário e confira ausência de duplicação.
2. Em outra competência, informe um compromisso passado. Confira Em atraso; conclua as etapas
   e libere. O resultado deve ser Descumprido, com instante/autor no histórico.
3. Altere um prazo com motivo, cancele e reative. Confira todos os marcos e antes/depois.
4. Abra duas abas e altere em uma. A outra deve recusar a versão antiga, sem sobrescrever.
5. Consulte com perfil Consulta e com membro cuja carteira foi revogada; alteração e acesso
   devem respeitar a autorização vigente. Tente também endereço de outro cliente/escritório.
6. Consulte uma rotina antiga já liberada sem SLA: não deve surgir horário ou resultado presumido.

Limite exato, fuso/DST, relógio, concorrência, falha de auditoria sem avanço parcial, migração e
revogação durante espera são cobertos por testes automatizados. Homologação manual segue separada.

## Implementação e recuperação

IFiscalRoutineSlaService é implementado pelo FiscalRoutineService scoped existente. Toda escrita
usa a FiscalRoutineLock da competência dentro de transação. Autorização é consultada sem tracking,
a rotina e o SLA são recarregados depois da espera; nenhuma nova ordem de locks é introduzida.
OfficeLocalTime converte o formulário de minuto, e o serviço confirma o fuso vigente antes de salvar.
Versão esperada, estado/autor/motivo e conteúdo distinguem retry exato de edição conflitante.

FiscalRoutineSla guarda o compromisso atual e resultado terminal; FiscalSlaAudit mantém Before,
After e Reason na auditoria humana existente. Índice parcial único por objeto/versão ordena e
impede histórico duplicado. A captura de resultado acontece apenas quando a etapa final avança,
antes do mesmo SaveChanges da rotina. Uma falha exige novo contexto/requisição para repetir.
Proteções sync/async conservam identidade/autoria de criação, resultados salvos e auditoria.

Migration aditiva `20261123000100_AddFiscalRoutineSlas`, sem backfill: tabela própria com FKs
compostas por rotina/escritório/cliente/atores e coerência de resultado/cancelamento. Down após
uso é recusado. Correções devem ser aditivas ou usar recuperação controlada de cópia. SQL
administrativo continua sujeito aos controles operacionais próprios. O backup PostgreSQL inclui
compromissos/resultados/auditoria; não apague volumes para atualizar.

Comandos, serviços e opções Docker continuam iguais. Sem worker, cron ou novo serviço. Homologação
manual, indicadores e fechamento da #181/v0.3 permanecem pendentes; esta fatia não libera produção.

## Evidência local de recuperação e publicação

O teste dirigido de recuperação foi ampliado para incluir quatro estados do SLA e sua auditoria,
consulta HTTP e retomada, comparando registros persistidos antes/depois de pg_dump/pg_restore.
O [harness nativo](native-recovery-validation.md) oferece essa evidência sem GitHub Actions.
A publicação Release da aplicação e a suíte combinada com indicadores são verificadas localmente.
Imagem/containers Docker não foram construídos neste executor e não são declarados aprovados;
a homologação de implantação continua separada da integração funcional sob a política local.
