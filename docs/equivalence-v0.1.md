# Evidência de equivalência da v0.1

**Data:** 15 de outubro de 2026  
**Resultado:** fluxo vertical aprovado para substituição do protótipo Django

## Escopo comparado

A equivalência cobre o primeiro fluxo vertical: escritório → administrador → autenticação →
cliente → responsável → onboarding → ativação → auditoria. A comparação considera comportamento e
invariantes, não uma tradução de arquivos ou igualdade de URLs e estruturas internas.

| Comportamento de referência | Evidência Django | Evidência .NET | Resultado |
| --- | --- | --- | --- |
| Setup cria escritório e administrador com senha protegida | `tests/test_bootstrap.py` | `AuthenticationFlowTests` e `BootstrapOfficeHandler` | Equivalente |
| Área de clientes exige autenticação | `tests/test_views.py::test_dashboard_requires_login` | `AuthenticationFlowTests` valida `401` na API e redirecionamento da página | Equivalente |
| Login cria sessão e logout a encerra | autenticação Django nas views | `AuthenticationFlowTests` valida cookie Identity e retorno a `401` após logout | Equivalente |
| Formulário cadastra cliente e redireciona ao detalhe | `test_admin_can_register_client_from_form` | `AuthenticationFlowTests` envia Razor form com antiforgery | Equivalente |
| Cadastro cria atribuição, seis tarefas e auditoria | `test_register_client_creates_assignment_tasks_and_audit` | `ClientRegistrationTests`, `VerticalFlowTests` e `AuthenticationFlowTests` | Equivalente |
| Analista não cadastra cliente | `test_analyst_cannot_register_client` | `ClientRegistrationTests::Analyst_cannot_register_client` e política `CanRegisterClients` | Equivalente |
| Responsável deve pertencer ao escritório | `test_responsible_from_another_office_rolls_back_everything` | `ClientRegistrationTests::Responsible_must_belong_to_same_office` | Equivalente |
| Usuário externo não acessa cliente | `test_user_cannot_access_client_from_another_office` | `OnboardingTests::User_from_another_office_cannot_change_client` e `GetClientHandler` | Equivalente |
| Conclusão de tarefa é idempotente | `test_complete_task_is_idempotent` | `OnboardingTests::Completing_task_twice_is_idempotent` | Equivalente |
| Última tarefa obrigatória ativa o cliente uma vez | `test_last_required_task_activates_client` | `OnboardingTests`, `VerticalFlowTests` e fluxo HTTP completo | Equivalente |
| Usuário de consulta não conclui tarefas | `test_viewer_cannot_complete_task` | `OnboardingTests::Assigned_viewer_cannot_complete_task` | Equivalente |
| Auditoria não pode ser alterada ou excluída | `test_audit_event_cannot_be_changed_or_deleted` | `VerticalFlowTests` e proteção do `AccountingOfficeDbContext` | Equivalente |
| Painel apresenta cliente cadastrado | `test_admin_sees_registered_client` | `AuthenticationFlowTests` consulta a Razor Page `/clients` | Equivalente |

## Diferenças intencionais

- Django usa o modelo de usuário próprio; .NET usa ASP.NET Core Identity vinculado a `TeamMember`.
- Django diferencia `public_id`; .NET usa UUID como identificador da primeira fatia.
- As rotas não precisam coincidir, pois os testes preservam resultados, permissões e transições.
- A API .NET é um contrato adicional e não existia como requisito do protótipo.
- O código Django foi removido da árvore ativa depois da aprovação e permanece recuperável na
  branch `archive/django-v0.1-final` e no histórico Git.

## Qualidade observada

O CI compila toda a solução, executa testes de domínio, arquitetura e integração contra PostgreSQL,
coleta cobertura Cobertura e constrói a imagem Docker. A linha de base medida neste incremento foi
de **93,0%**, acima do bloqueio global de **85%**. Migrações e arquivos Razor gerados são excluídos
da métrica; os formulários Razor são exercitados por testes HTTP com antiforgery real.

## Decisão

A implementação .NET é a única fonte de verdade ativa do produto. Em 18 de outubro de 2026, o
protótipo Django foi removido do diretório principal, junto com suas dependências, testes e job de
CI. A branch `archive/django-v0.1-final` e o histórico Git preservam a referência. Essa limpeza não
altera a aceitação funcional da v0.1.

Esta aprovação não libera dados reais. MFA, HTTPS obrigatório, gestão de segredos,
backup/restauração, observabilidade e homologação de segurança continuam obrigatórios antes do
piloto.

