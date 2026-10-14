# Guia do usuário

**Versão do documento:** 0.2  
**Aplicação atual:** fundação interna em desenvolvimento, não autorizada para dados reais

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
- consulta do cliente e da auditoria pela API de desenvolvimento.

A interface web definitiva e a autenticação real ainda não foram portadas. O cabeçalho técnico
usado pelos testes não substitui login e não deve ser utilizado em ambiente público.

## Acesso

Somente pessoas autorizadas pela entidade parceira poderão utilizar o sistema. Cada usuário deve
usar sua própria conta e não compartilhar credenciais.

Os papéis atuais são:

- `ADMIN`: administração do escritório;
- `ACCOUNTANT`: operação contábil autorizada;
- `ANALYST`: execução das tarefas atribuídas;
- `VIEWER`: consulta conforme permissão.

## Fluxo atual de cadastro e onboarding

1. entrar com uma conta autorizada, após a autenticação da v0.1 ser concluída;
2. acessar a área de clientes;
3. cadastrar os dados básicos da empresa ou pessoa;
4. definir o responsável;
5. revisar as tarefas de onboarding geradas;
6. concluir cada tarefa com a evidência necessária;
7. confirmar a ativação do cliente;
8. consultar o histórico quando necessário.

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
