# Changelog

## Unreleased — migração .NET

- adicionado painel do cliente com indicadores e listas recentes de solicitações e documentos;
- priorizadas no portal as solicitações que aguardam resposta e os documentos ainda em tratamento;
- adicionado `GET /api/v1/portal/dashboard`, protegido pela política e pelo vínculo do contato;
- adicionado o estado **Análise concluída** entre conferência e entrega de documentos;
- entrega ao cliente agora exige conclusão explícita da análise, registrada no histórico;
- adicionado painel operacional interno com indicadores e filas de solicitações e documentos;
- adicionadas notificações persistentes por responsável para solicitações, comentários, decisões e uploads do cliente;
- adicionados endpoints de painel, consulta de notificações e marcação individual de leitura;
- mantido nas notificações somente tipo e referências, sem duplicar comentários ou nomes de arquivos;
- adicionada migração `202610180005_AddInternalNotifications` e testes de autorização e fluxo integrado;
- removido o protótipo Django do projeto ativo após a equivalência funcional da v0.1;
- preservado o último estado conjunto na branch `archive/django-v0.1-final` e no histórico Git;
- removidos dependências, testes e job de CI Python, mantendo a validação exclusivamente em .NET;
- migrado o consolidador de cobertura para uma ferramenta .NET incluída na solução;
- adicionado fluxo de documentos com recebimento pelo portal, classificação, versões e entrega;
- adicionada validação de assinatura para PDF, PNG e JPEG, limite de 10 MB e nomes internos aleatórios;
- adicionado volume Docker `accounting_documents` para armazenamento local de desenvolvimento;
- adicionados histórico imutável, downloads autorizados e testes negativos de isolamento por cliente;
- adicionada migração `202610180004_AddClientDocuments` e documentação da decisão de armazenamento;
- adicionada recuperação de senha por link de 30 minutos, resposta não enumerável e uso único;
- adicionadas revogação de sessões, persistência das chaves do Data Protection e entrega SMTP/arquivo de desenvolvimento;
- preservado o validador nativo de `security stamp` ao personalizar redirecionamentos do cookie;
- adicionado comando administrativo interativo de emergência e auditoria de segurança sem senha ou token;
- adicionada migração `202610180003_AddPasswordRecoveryAudit` e teste integrado do fluxo;
- adicionados comentários visíveis às duas partes no histórico das solicitações;
- adicionado pedido de aprovação pela equipe e decisão de aprovar ou rejeitar pelo cliente;
- adicionada proteção para impedir encerramento enquanto houver aprovação pendente;
- confirmada manualmente a revogação do autenticador anterior e a emissão de novos códigos de recuperação;
- adicionadas abertura e consulta de solicitações no portal, com escopo derivado das claims;
- adicionada triagem interna com estado, prioridade, prazo e atribuição ao operador;
- adicionados agregado, histórico de atividades, persistência PostgreSQL e testes de isolamento;
- adicionado QR Code TOTP gerado localmente, sem serviço externo, com resposta `no-store`;
- adicionado login por código de recuperação de uso único;
- adicionada área de segurança para regenerar códigos ou trocar o autenticador mediante senha e TOTP;
- ampliado o teste integrado para recuperação, reuso negado, regeneração e revogação do portal;
- adicionada identidade externa vinculada ao contato, sem herdar papéis da equipe;
- adicionado convite aleatório de 24 horas e uso único, com somente SHA-256 persistido;
- adicionado MFA TOTP obrigatório antes da liberação do portal e códigos de recuperação;
- adicionados portal básico, política por claims e teste integrado de isolamento das rotas internas;
- adicionada migração EF Core `202610160003_AddPortalIdentity`;
- iniciada a v0.2 com contatos internos por cliente, papéis operacionais e e-mail único;
- adicionados endpoint, formulário web, migração EF Core e auditoria para inclusão de contatos;
- ampliados testes de domínio e o fluxo HTTP integrado para o primeiro incremento da v0.2;
- criada a solução .NET 10 em camadas Domain, Application, Infrastructure e Api;
- portado o fluxo escritório → equipe → cliente → onboarding → auditoria;
- adicionados EF Core, PostgreSQL e migração inicial;
- adicionados testes de domínio e integração com PostgreSQL;
- adicionados API mínima, health checks, Docker multi-stage e Compose;
- ampliada a CI para compilar, testar e construir a imagem .NET sem abandonar a validação Django;
- substituído `X-Actor-Id` por ASP.NET Core Identity, cookie, lockout, claims e políticas;
- adicionadas telas de setup, login, lista, cadastro, detalhe e onboarding de clientes;
- adicionado teste HTTP integrado para acesso anônimo, setup, login e cadastro autenticado.
- ampliado o teste HTTP até formulários Razor, conclusão do onboarding, ativação e auditoria;
- adicionados testes de arquitetura das dependências entre camadas;
- adicionada coleta Cobertura com linha de base de 93,0% e bloqueio mínimo de 85%;
- documentada a equivalência funcional e formalizada a implementação .NET como fonte de verdade.

## 0.1.0-dev — 2026-10-08

- redefinição do produto como central operacional integration-first;
- estrutura Django modular com PostgreSQL e Docker;
- usuários vinculados ao escritório e papéis iniciais;
- empresas clientes e atribuições de acesso;
- checklist automático de onboarding;
- conclusão de tarefas e ativação automática do cliente;
- auditoria acrescentável;
- catálogo de fornecedores de integração;
- painel web responsivo inicial;
- comando de bootstrap seguro;
- 13 testes automatizados e cobertura superior a 90%;
- pipeline de qualidade e integração contínua.

