# Guia do usuário

**Versão do documento:** 0.4  
**Aplicação atual:** fluxo da v0.1 validado internamente, não autorizado para dados reais

## Finalidade

O Accounting Office será a central web da entidade contábil parceira para organizar clientes,
documentos, solicitações, prazos, entregas, honorários e integrações.

O sistema não substitui a conferência profissional nem os sistemas oficiais de contabilidade,
folha, fiscal e transmissão de obrigações.

## Funcionalidades preservadas na fundação .NET

- criação inicial do escritório e do administrador;
- cadastro de clientes PF e PJ;
- atribuição de responsável;
- checklist automático de onboarding;
- conclusão das tarefas de implantação;
- ativação do cliente após o checklist;
- consulta da trilha de auditoria;
- login individual com sessão protegida;
- painel web de clientes, cadastro e conclusão do onboarding;
- consulta do cliente e da auditoria pela API de desenvolvimento.

A interface atual é mínima e serve para validar o fluxo da v0.1. Ela ainda não representa a
experiência definitiva nem autoriza uso em ambiente público ou com dados reais.

O fluxo foi verificado automaticamente desde a criação do escritório até a ativação do cliente e a
consulta da auditoria. Essa validação confirma o comportamento da versão, mas não substitui os
controles de segurança necessários ao piloto.

## Acesso

Somente pessoas autorizadas pela entidade parceira poderão utilizar o sistema. Cada usuário deve
usar sua própria conta e não compartilhar credenciais.

Os papéis atuais são:

- `ADMIN`: administração do escritório;
- `ACCOUNTANT`: operação contábil autorizada;
- `ANALYST`: execução das tarefas atribuídas;
- `VIEWER`: consulta conforme permissão.

## Primeiro acesso

1. abrir `/setup` uma única vez;
2. preencher os dados fictícios do escritório e do administrador;
3. criar uma senha com ao menos dez caracteres, maiúscula, minúscula, número e símbolo;
4. entrar em `/account/login` com o e-mail administrativo.

Não compartilhe a conta. A criação de novos usuários e MFA serão entregues antes do piloto.

## Fluxo atual de cadastro e onboarding

1. entrar com uma conta autorizada;
2. acessar a área de clientes;
3. cadastrar os dados básicos da empresa ou pessoa;
4. o primeiro fluxo atribui automaticamente o usuário atual como responsável;
5. revisar as tarefas de onboarding geradas;
6. concluir cada tarefa com a evidência necessária;
7. o sistema ativa o cliente automaticamente após as seis tarefas;
8. consultar o histórico pela API quando necessário.

## Limitações e segurança

- utilizar somente dados fictícios até a liberação formal do piloto;
- não expor a fundação atual à internet;
- conferir informações antes de qualquer decisão profissional;
- não inserir certificados, tokens, senhas ou segredos no sistema atual;
- não considerar o protótipo como sistema oficial de folha, fiscal ou contabilidade;
- comunicar falhas ao responsável técnico e manter procedimento alternativo para rotinas críticas;
- a disponibilidade e o suporte dependerão do contrato firmado com a entidade autorizada.

## Próximas versões

O roteiro de evolução inclui portal do cliente, documentos, solicitações, rotinas, departamento
pessoal, fiscal, contábil, integrações e honorários. Este guia será ampliado junto com cada fluxo
entregue.
