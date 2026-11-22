# Calendário de obrigações informadas pelo escritório

Primeira fatia de calendário da [#181](https://github.com/ViniciusSilva97/accounting-office/issues/181),
acompanhada na [#200](https://github.com/ViniciusSilva97/accounting-office/issues/200).
Decisão: [ADR0031](decisions/0031-manual-fiscal-obligation-calendar.md).

## Usar o calendário

Abra **Carteira fiscal → Calendário de obrigações**. Escolha o **Mês do vencimento**,
pendentes ou todas e responsável (todos, minhas obrigações ou sem responsável).
A lista apresenta até 50 registros por página, somente da carteira autorizada.

O cadastro do cliente também oferece **Calendário de obrigações**, já filtrado pela empresa.
Nessa visão, membros com permissão de alteração podem usar **Cadastrar obrigação**.

1. Informe competência, título, vencimento e, opcionalmente, responsável e referência em texto.
2. Confira os dados e use **Salvar planejamento**.
3. Abra o item pelo calendário para alterar título, vencimento, responsável ou referência,
   informando motivo. A competência permanece a do cadastro; para corrigir uma competência
   errada, cancele o registro e cadastre outro, preservando o histórico.
4. Em **Acompanhamento**, informe motivo ou referência de comprovante e use **Registrar
   conclusão** ou **Cancelar obrigação**.
5. Uma obrigação concluída/cancelada pode ser **Reaberta para acompanhamento**, com motivo,
   antes de editar ou mudar entre conclusão e cancelamento.

Salvar novamente os mesmos dados não cria versão. Repetir o envio inicial não duplica o
cadastro. Se outra aba alterou o registro, confira o estado atualizado antes de repetir.
Não há exclusão física pela interface. O histórico mostra até 20 alterações recentes, com
autor, motivo e planejamento anterior/posterior, em ordem de versão mesmo com horários iguais
ou relógio ajustado para trás. O armazenamento de auditoria preserva as versões mais antigas.

## Competência, vencimento e situação

A competência identifica o período ao qual a obrigação se refere. O calendário filtra pelo
vencimento informado, que pode ocorrer em outro mês. O vencimento é uma data sem horário;
o destaque de atraso considera o dia atual no fuso do escritório e somente itens pendentes.
Concluídos/cancelados continuam consultáveis ao escolher **Todas**.

Os dados são registrados pela equipe para conferência profissional. A referência é texto,
sem coleta automática de páginas, validação de legislação ou publicação de regra legal.
Não há agenda oficial pré-carregada, ajuste automático de feriados ou cálculo tributário.
Registrar conclusão declara o acompanhamento pela equipe; não prova transmissão nem
substitui os comprovantes oficiais. Registre uma referência verificável para a conferência.

Esta entrega não altera o prazo interno, o progresso ou a liberação da rotina fiscal e não
cria dependências automáticas entre a obrigação e o checklist. Recorrência/geração mensal
mantém sua própria autorização. Regras, dependências e SLA serão entregas separadas da #181.

## Permissões

Administradores consultam o escritório; os demais membros precisam de atribuição ativa ao
cliente. Perfil Consulta acompanha registros/histórico e não altera dados. O backend revalida
carteira e perfil, inclusive depois de aguardar a trava de escrita e com sessão antiga aberta.

Novo planejamento e edição exigem cliente ativo ou em onboarding. Se indicado, o responsável
precisa estar ativo e ter acesso de alteração ao cliente. Se ele perder acesso depois, o
registro continua mostrando seu nome; editar requer escolher outro ou retirar a atribuição
explicitamente. As transições de acompanhamento de registros existentes continuam disponíveis
à equipe autorizada, inclusive para cancelar ou revisar obrigações de clientes suspensos/encerrados.
Outra empresa/escritório e o portal externo não recebem acesso ao calendário interno.

## Teste dirigido com dados fictícios

- Cadastre obrigação da competência janeiro com vencimento em fevereiro. Consulte ambos os
  meses: deve aparecer em fevereiro, mantendo a competência janeiro.
- Reenvie o cadastro inicial: um registro e uma versão de criação. Abra duas abas e edite
  em uma; a segunda deve recusar a versão antiga sem sobrescrever o planejamento.
- Altere vencimento/responsável com motivo; confira antes/depois no histórico.
- Conclua com referência, confira ausência em pendentes e presença em todas. Reabra e
  cancele; os marcos anteriores devem permanecer.
- Consulte com analista atribuído e com perfil Consulta. Retire a carteira: novos acessos
  devem ser negados, inclusive por endereço copiado. Tente outra empresa/escritório.
- Use um responsável sem acesso: o backend deve recusar o planejamento. Confira que as
  rotinas fiscais e a automação anteriores mantiveram seus dados.

Falha técnica, empate/retrocesso do relógio, paginação, concorrência e revogação durante
espera são exercitados em testes automatizados, sem alterar relógio ou banco do usuário.

## Implementação e operação

IFiscalObligationService é o contrato Application; FiscalObligationService usa consultas EF
com filtros de autorização, data, situação e responsabilidade antes da paginação no SQL.
Escritas usam transação e trava própria por ID de obrigação; não há nova ordem de locks na
rotina fiscal, pois este módulo ainda não a modifica. Nonce no cadastro e versão de controle
impedem duplicação e edição desatualizada. Registro e AuditEvent são atômicos; falha técnica
exige nova requisição/contexto para repetir, sem gravar apenas uma das partes.

Migration aditiva `20261122000200_AddFiscalObligations`, sem geração/backfill de obrigações.
FKs compostas protegem escritório/cliente/atores. Índice parcial no histórico garante uma
alteração por obrigação/versão e permite ler a versão mais recente sem depender do relógio.
O formato dos metadados deste histórico é o contrato FiscalObligationAudit (Before/After/Reason).
Competência e autoria/data de criação não são editáveis após salvar; cancelamento substitui
exclusão, e a auditoria continua protegida nos dois SaveChanges. SQL administrativo permanece
sujeito a controles próprios.

Docker mantém comandos, serviços e opções atuais. O backup PostgreSQL inclui calendário e
auditoria. Down com obrigações ou seu histórico é recusado; usar correção aditiva ou recuperação
controlada de cópia. Não apague volumes para atualizar. Homologação manual e os próximos
incrementos permanecem na #181; esta entrega não fecha a v0.3 nem libera produção.
