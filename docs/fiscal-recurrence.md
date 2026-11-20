# Recorrência fiscal assistida

Entrega da [#193](https://github.com/ViniciusSilva97/accounting-office/issues/193), dentro da
[v0.3/#181](https://github.com/ViniciusSilva97/accounting-office/issues/181).
Decisão: [ADR 0028](decisions/0028-assisted-fiscal-recurrence.md).

## Funcionamento

Cada cliente pode ter uma configuração mensal com responsável, modelo e próxima competência.
O modo é **assistido**: ativar a configuração permite confirmar cada mês pela interface;
não há worker, horário agendado ou execução automática nesta entrega. Nenhuma configuração
assistida poderá ser reinterpretada como autorização automática por uma implementação futura.

Administradores ativos configuram, pausam, retomam e confirmam execuções. A equipe continua
acessando as rotinas geradas conforme sua carteira. O responsável escolhido precisa estar
ativo e ter permissão de alteração do cliente no momento da criação.

O modelo escolhido é uma família do catálogo ou o padrão do escritório. A cada mês, a prévia
resolve a revisão aplicável e a confirmação fixa essa revisão na nova rotina, conforme o
[guia de seleção](fiscal-model-selection.md). Não há classificação tributária automática.

## Configurar, executar e retomar

1. Abra a rotina fiscal do cliente e use **Recorrência mensal assistida** como administrador.
2. Confira competência e modelo; selecione o responsável e, se desejar, a ativação assistida.
3. Use **Conferir configuração** e **Confirmar configuração**. A prévia não grava.
4. Na seção da próxima competência, confira modelo, revisão e responsável. Use
   **Confirmar competência e registrar recibo** para gerar ou reconhecer uma rotina existente.
5. Consulte o recibo e a próxima competência. O mês avança somente após o resultado persistido.

**Pausar recorrência** mantém o mês pendente. Para retomar, confira a configuração, marque
a ativação e confirme novamente. A versão de controle impede que uma aba antiga sobrescreva
uma alteração ou um avanço mensal mais recente.

Alterar manualmente o mês pendente exige motivo. Isso registra a mudança de fila na auditoria;
não cria, apaga ou declara executadas as competências intermediárias. Planejamento de meses
futuros é permitido mediante confirmação humana explícita.

Conferir outro mês ou modelo na página prepara uma alteração de configuração. A execução da
configuração atual só aparece quando a prévia corresponde ao mês e à família configurados.

## Resultados e falhas

| Recibo | Efeito |
| --- | --- |
| Rotina criada | conserva origem/títulos e atribui responsável; avança um mês |
| Rotina já existente | conserva integralmente origem, progresso, responsável, prazo e revisor; avança um mês |
| Execução bloqueada | registra motivo, exige revisão e mantém o mês pendente |

Mudança do modelo após a prévia, cliente indisponível ou perda de acesso do responsável podem
bloquear uma execução. Confira a configuração e ative novamente após tratar o motivo.
Nenhum bloqueio de negócio é apresentado como competência concluída.

Falha técnica reverte rotina, planejamento, cursor, recibo e auditoria da execução juntos.
Se não houve recibo concluído, a confirmação pode ser repetida. Se a gravação já foi concluída
e a resposta se perdeu, repetir a mesma versão/competência retorna o recibo existente sem
avançar novamente. Reutilizar a versão para outro mês é rejeitado.

Os recibos são imutáveis, com autor real da confirmação, responsável e horário local do escritório.
São exibidos 20 por página. Pausar conserva o histórico; não há exclusão da configuração.

## Teste dirigido com dados fictícios

- Crie uma configuração pausada, confira que a prévia não gravou e confirme sua criação.
  Ative após nova prévia; execute uma competência e confira responsável e próximo mês.
- Reenvie a mesma confirmação e abra duas abas: deve existir um recibo e uma rotina por
  competência, sem dois avanços mensais.
- Pause e retome; confirme que o mês pendente é preservado. Tente alterar esse mês sem motivo.
- Use uma competência já aberta com progresso/prazo: a execução deve reconhecer sua existência
  e preservar os dados. Confira o histórico original da rotina.
- Publique uma revisão que altere a seleção entre prévia e execução ou retire o acesso do
  responsável: deve haver bloqueio registrado e nenhum avanço do mês.
- Consulte com analista ou outro escritório: configuração/execução devem ser negadas.

## Banco, operação e continuidade

Migration aditiva `20261119000100_AddFiscalRecurrences`: configuração, recibos e chaves compostas
para escritório/cliente. Não gera configurações ou competências existentes automaticamente.
Down com configuração/recibos é recusado; usar correção aditiva ou recuperação controlada da cópia.
O backup PostgreSQL atual inclui essas tabelas. Docker permanece com os comandos habituais,
sem variável para habilitar agendamento, novo serviço ou dependência.

A transação compartilha o contexto da rotina fiscal. Ordem: lock de recorrência por cliente,
FiscalRoutineLock por cliente/competência e lock de conteúdo existente. Inserção de rotina,
planejamento, recibo, avanço e auditoria são atômicos. Uma falha técnica exige nova tentativa
em um novo escopo de requisição, descartando o contexto que falhou.

Proteções nos dois SaveChanges impedem apagar a configuração, alterar recibos ou reinterpretar
seu modo. Chaves compostas impedem recibos cruzados no banco; SQL administrativo permanece
sujeito a controles próprios. Testes usam falha induzida de inserção para verificar rollback.

Recorrência assistida está disponível. Automação em segundo plano, consentimento específico,
identidade de auditoria de sistema e tratamento operacional do agendamento exigem PR própria.
Calendário/dependências/SLA, indicadores e homologação também continuam na #181.
