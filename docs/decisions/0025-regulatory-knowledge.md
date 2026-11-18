# ADR 0025 — Conhecimento regulatório versionado e avaliação explicável

Data: 18/11/2026. Estado: direção arquitetural aceita para evolução futura; implementação não iniciada.
Rastreamento: [#187](https://github.com/ViniciusSilva97/accounting-office/issues/187).
Preserva [integration-first](0001-integration-first.md), estado relacional e histórico acrescentável
(ADR 0012), monólito modular e o [roteiro](../roadmap-v1.md).

## Contexto e objetivo

O escritório precisa identificar mudanças relevantes para sua carteira e fundamentar orientações
fiscais, contábeis e de pessoal. Conteúdo publicado, interpretação revisada e aplicabilidade a
uma empresa são informações diferentes. Um documento recente não comprova cobertura completa
nem resolve sozinho exceções, vigência, dados ausentes ou conflitos.

A proposta usa GitHub para preparação/revisão, pacotes aprovados para distribuição e PostgreSQL
para operação. Começar com um caso delimitado e demonstrar seu ciclo completo antes de ampliar.
Não criar agora coletor universal, linguagem própria, microsserviços, banco vetorial ou motor
genérico de tributos/folha/escrituração.

## Decisão e responsabilidades

| Parte | Responsabilidade | Limite |
| --- | --- | --- |
| Fontes oficiais | evidência normativa com origem e data da consulta | documento não equivale a interpretação |
| GitHub | autoria, revisão por PR, testes e histórico de conteúdo | sem cadastros/documentos reais de clientes |
| Publicação aprovada | pacote imutável e manifesto com procedência verificável | merge isolado não ativa regra em produção |
| Importador da aplicação | validar, importar e ativar versões aprovadas | não executa código baixado nem atualiza o software |
| PostgreSQL | versões importadas, avaliações, revisões e ciência por escritório | fonte operacional de autorização e estado |
| Avaliador | regras explícitas sobre perfil autorizado na data pertinente | resultado reproduzível, independente de IA |
| IA | descobrir mudanças, propor resumos/regras e explicar evidências | não aprova a própria interpretação nem altera regras silenciosamente |
| Equipe do escritório | revisar interpretação e decidir encaminhamento | aprovação e destinatários ficam auditados |

Manter as responsabilidades nas camadas atuais da solução. Criar contratos apenas ao implementar
uma fronteira necessária. Pesquisa Meilisearch, se utilizada, permanece índice reconstruível;
não decide permissões ou aplicabilidade. Nenhuma dependência de Azure é necessária.

## Organização e contrato de conteúdo

Diretório previsto: `knowledge/regulatory/`, criado junto do primeiro conteúdo validado.
Separar catálogo de fontes, documentos/resumos, regras estruturadas e casos fictícios. Markdown
serve à leitura humana; o avaliador consome esquema estruturado validado, inicialmente com
condições e ações limitadas ao primeiro caso. Não aceitar expressões de código arbitrário.

O contrato será especificado na primeira fatia executável e precisa contemplar:

- identificadores estáveis, versão do esquema e do pacote, arquivos, tamanhos e hashes;
- órgão/jurisdição, ato/dispositivo, URL oficial, consulta e evidência da versão coletada;
- publicação, vigência e período de efeitos, inclusive transições e retificações;
- relação entre alteração/revogação e documento anterior, sem apagar história;
- distinção entre fonte, resumo e interpretação; responsável e evidência da revisão;
- escopo de cobertura e condições explícitas de inclusão/exclusão;
- condições necessárias, resultado esperado e exemplos positivos, negativos e inconclusivos.

Um hash detecta mudança de bytes, mas não comprova autoria. A publicação precisa vincular pacote
a origem e revisão aprovadas, usando mecanismo de autenticidade escolhido e testado na entrega.
Conteúdo externo é entrada não confiável: limitar tamanho, caminhos e formatos; não executar
instruções encontradas em páginas/documentos. Falha de esquema ou procedência rejeita o pacote.

## Publicação, sincronização e disponibilidade

Pesquisa → proposta por PR → validações/casos → revisão profissional → publicação versionada.
Pesquisa pode ser assistida por IA; a frequência e o responsável por acompanhar cada fonte
precisam ser explícitos. Consulta técnica bem-sucedida não comprova revisão normativa.

O importador será tarefa da aplicação, inicialmente consultando versões a cada 12 horas,
com intervalo configurável e acionamento manual autorizado. Usar persistência de execução,
exclusão mútua, retentativas limitadas e retomada idempotente. Tratar como rotina do produto,
não como agendamento do chat ou script isolado sem acompanhamento.

Baixar apenas o pacote autorizado com credencial mínima de leitura. Validar em área temporária,
importar uma versão inativa e ativar sua referência numa transação curta. Avaliações em execução
mantêm a versão capturada no início. Falhas preservam a última versão válida e geram diagnóstico;
não deixar consultas normais dependerem da disponibilidade do GitHub.

Registrar separadamente tentativa de sincronização, importação, pesquisa das fontes, revisão,
versão ativa e cobertura. Mostrar ausência de pacote e desatualização sem indicar conformidade.
Permitir retorno a versão anterior aprovada, com auditoria e nova avaliação dos impactos.
Não usar `git pull` da aplicação como mecanismo de atualização de conteúdo ou algoritmo.
Mudança do avaliador executável segue PR, testes, CI e implantação próprios.

## Modelo operacional e autorização

No PostgreSQL, separar conceitualmente pacote/revisão normativa, regra, execução de avaliação,
resultado por empresa e tratamento do aviso. O desenho de tabelas/migrações depende da primeira
entrega; estes nomes são conceitos, não entidades já implementadas.

Conteúdo geral aprovado pode ser compartilhado, mas interpretações específicas do escritório,
cadastros, avaliações, comentários e ciência exigem escopo do escritório/cliente. Não permitir
que customização de um escritório contamine os demais. O contexto da empresa nunca retorna
ao repositório de conteúdo; envio a fornecedor de IA exige decisão própria sobre dados/permissões.

Capturar versão do pacote e avaliador, referência ao perfil e dados mínimos necessários à
reprodução, data pertinente e justificativa. Proteger acesso e retenção dessas evidências;
histórico acrescentável não significa retenção ilimitada de dados pessoais nem Event Sourcing.
Usar recursos de auditoria, autorização e processamento durável existentes antes de criar outros.

## Avaliação e experiência do usuário

Selecionar candidatos por regime e seu histórico, atividades, natureza jurídica, estabelecimentos,
localidade, serviços, competência e eventos de pessoal, apenas quando necessários ao caso.
O cadastro atual não substitui o perfil histórico de uma competência passada.

Resultados distinguem aplicável, não aplicável e inconclusivo. Uma regra só determina aplicabilidade
quando os dados necessários são suficientes; fonte ausente, conflito ou cobertura insuficiente
gera pendência. Não resolver conflitos jurídicos pela última publicação ou por prioridade inventada.

Reavaliar por nova versão, mudança relevante de perfil, início de vigência ou correção revisada.
Deduplicar processamento por empresa, regra/revisão, contexto pertinente e versão do avaliador;
não repetir alerta em cada sincronização. Uma alteração material gera revisão do aviso, preservando
ciências anteriores; não marcar mudança nova como já conferida.

Cada aviso apresenta mudança, empresa potencialmente afetada, motivo, fonte, datas, limitações,
responsável e próxima ação. Separar avaliação técnica de conferência humana. Cliente só recebe
orientação aprovada e autorizada; retirada/correção de orientação anterior também deve ser comunicada.
Não alterar apurações, lançamentos ou transmitir obrigações como efeito de um aviso.

## Calculadora RTC

A calculadora oficial é integração independente: adaptador para API, versão/tabelas fixadas,
memória de cálculo e testes de contrato/regressão. Seu resultado pode ser evidência de uma
avaliação, sem substituir revisão ou ampliar a cobertura das regras contábeis/DP.

Referências de estudo: [publicação da Receita](https://www.gov.br/receitafederal/pt-br/assuntos/noticias/2026/novembro/receita-federal-publica-primeiro-codigo-fonte-aberto-no-github-e-amplia-transparencia-da-reforma-tributaria),
[API do regime regular](https://github.com/ReceitaFederal/calculadora-rtc-regime-regular)
e [licença](https://github.com/ReceitaFederal/calculadora-rtc-regime-regular/blob/main/LICENSE).
Conferência inicial registrada na #187; revalidar versões, abrangência e licenças antes de incorporar.
Não reescrever suas fórmulas em C# por conveniência.

## Sequência de implementação e aceite

Reavaliar o início na etapa fiscal/v0.5, com integração RTC estudada também na v0.7. Conhecimento
contábil/DP acompanha seus módulos. A #181 permanece a prioridade funcional; nenhuma etapa
abaixo passa a bloquear a v1.0 automaticamente.

1. **Prova vertical interna:** escolher uma orientação com fonte oficial, jurisdição, período,
   conjunto de empresas e responsável delimitados; cadastrar um pacote revisado manualmente,
   importar no banco e exibir avaliação explicada apenas à equipe. Testar aplicação, exclusão,
   dados faltantes, vigência, histórico cadastral e isolamento. Sem coleta autônoma neste passo.
2. **Distribuição confiável:** implementar publicação/autenticidade, consulta periódica, validação,
   ativação atômica, indisponibilidade, concorrência, repetição e reversão. Testar pacote adulterado
   e incompatível sem perder a versão válida; acompanhar saúde e atualidade.
3. **Tratamento e portal:** revisão por responsável, deduplicação, reavaliação por contexto/data,
   ciência, correções e publicação autorizada ao cliente. Testar revogação de acesso e concorrência.
4. **Pesquisa assistida:** monitorar poucas fontes definidas, detectar mudança, produzir proposta
   com evidência e exigir revisão. Medir falsos positivos, lacunas e tempo de revisão antes de ampliar.
5. **Ampliação e RTC:** novos domínios/casos e prova de cálculo oficial em fatias independentes.
   Editor interno de conteúdo somente quando o fluxo por PR se tornar obstáculo demonstrado.

Cada fatia exige issue própria, critérios de aceite, documentação nas três trilhas, CI e meta
global de cobertura >=85%, guard async, teste de autorização e de falha pertinente. Dependências,
migrações, backup/restore e flags são avaliados quando existirem mudanças executáveis.

## Alternativas e consequências

- Ler Markdown e perguntar à IA a cada avaliação: facilita protótipo, mas dificulta reprodução,
  testes de regressão e distinção entre interpretação e regra aprovada; não é o avaliador escolhido.
- Ler diretamente GitHub a cada consulta: acopla atendimento à rede e dificulta estado operacional;
  importar versões aprovadas resolve essa fronteira.
- Painel editorial completo ou plataforma externa especializada: avaliar quando volume, cobertura,
  custo de revisão e contratos justificarem; evitar construir uma editora normativa antecipadamente.
- Algoritmo universal para toda legislação: escopo sem cobertura demonstrável; substituir por
  orientações pequenas com limites explícitos e ampliação medida.

O benefício esperado é explicar e rastrear decisões com manutenção gradual. O custo recorrente
principal continua sendo curadoria e revisão profissional. Planejar responsáveis e cobertura
antes de prometer atualização completa ou conformidade automática.
