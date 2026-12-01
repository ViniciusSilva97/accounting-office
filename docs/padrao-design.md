# Padrão visual e de navegação do Empreende Conecta

Referência de projeto para as telas existentes e para os novos módulos. A proposta aprovada pode ser consultada no [PDF das telas](https://chatgpt.com/library?file_id=libfile_4b64c0d38dfc81919b8c52e9681e90d1&account_id=personal) e no [protótipo navegável](https://chatgpt.com/library?file_id=libfile_98a9f19646688191830426d1f630d59e&account_id=personal). Os dados desses exemplos são fictícios.

## Identidade e hierarquia

- Use a marca Empreende Conecta e a assinatura SEV LABS na estrutura compartilhada. No escritório, use a navegação lateral clara, fundo neutro e superfícies brancas. Reserve o verde escuro para a ação principal ou o contexto selecionado. A sala de reunião pode usar um palco escuro para separar a chamada dos controles e do chat.
- Apresente o título, o contexto necessário para agir e a ação principal na abertura da página. Ordene o restante pelo que o usuário precisa resolver. Use tipografia, alinhamento e espaço para agrupar informações.
- Reaproveite os tokens de cor, classes e componentes de `workspace.css` e `app.css`. Prefira rótulos e ações consistentes entre módulos. Estados precisam de texto legível acompanhado de cor quando útil.
- Use uma ação primária por área de trabalho. Posicione ações de apoio próximas aos itens afetados. Antes de confirmar uma alteração sensível, mostre o alvo e o efeito.

## Navegação e comportamento

- Mantenha as entradas do escritório agrupadas por operação e conta. Preserve a navegação adequada ao perfil e a autorização no servidor.
- Use os ícones de contorno de `_WorkspaceIcon.cshtml` nos menus do escritório e do portal. Acompanhe cada ícone de um rótulo visível e mantenha o nome acessível no próprio controle.
- Em listas, priorize identificação, situação e próxima ação. Use um painel de detalhe adjacente quando houver espaço. Em telas pequenas, deixe a lista e o detalhe ocuparem a largura disponível em etapas distintas.
- Preservar contexto inclui voltar da rotina à competência e aos filtros selecionados, retornar da reunião ao período da agenda e manter o rascunho ao atualizar uma conversa. Use parâmetros conhecidos de rota ou estado local de interface conforme o fluxo.
- Ao abrir um registro conhecido, navegue até o registro ou a seção correta. Em consultas do Assistente IA, acompanhe a síntese com um link para a origem, de preferência já filtrada.
- No portal, **Documentos** reúne envios e entregas, **Solicitações** acompanha pedidos com situação própria, **Conversas** reúne mensagens e **Reuniões** concentra horários, recepção e acesso à sala. Na abertura de cada página, deixe claro o próximo passo. Links entre essas áreas devem chegar ao item ou formulário de destino.
- Nas listas do portal, coloque os registros antes do formulário de criação. Ofereça um atalho no cabeçalho para chegar ao formulário em telas estreitas. Na sala, priorize os controles da chamada e dê atalhos para a conversa e os documentos, com opções de gestão agrupadas.
- Use elementos HTML semânticos, foco visível, rótulos para leitores de tela, estados legíveis sem depender da cor e controles utilizáveis por teclado e toque. Respeite preferências de movimento reduzido quando houver animação.

## Composição por área

| Área | Organização |
| --- | --- |
| Painel | Prioridades fiscais com prazo interno e responsável. Acompanhamento do dia e resumo operacional ao lado. Notificações, solicitações, fila de arquivos e documentos abaixo. |
| Clientes | Busca e lista de empresas com situação e responsável. Detalhe com pendências e atalhos do cliente selecionado. |
| Carteira Fiscal | Competência e filtros de situação e responsabilidade visíveis. Por empresa, mostrar prazo interno, progresso e próxima ação. |
| Agenda e reuniões | Agenda por período ao lado da recepção. Na sala, controles da chamada previsíveis, conversa e documentos acessíveis. |
| Assistente IA | Pergunta, síntese, origem consultável e resumo da carteira. Estado do recurso e permissões da equipe visíveis. |
| Equipe | Lista de pessoas e seus perfis. Detalhe destaca os clientes atribuídos e o efeito de uma alteração de acesso. |
| Segurança | Estado da autenticação em duas etapas primeiro. Autenticador e recuperação de acesso com ações explícitas. |

## Aplicação no código

1. Use o layout Razor compartilhado e as rotas, consultas e formulários existentes. Mantenha a lógica de negócio nos serviços e políticas atuais. A composição de tela pode selecionar e ordenar os dados autorizados para facilitar a leitura.
2. Valide os estados de página vazia, carregamento ou erro quando aplicáveis, os caminhos de volta e os casos de permissões. Confira em desktop e tela estreita. Para navegação e ações importantes, teste com teclado e com dados fictícios.
3. Registre a aplicação por módulo em PRs pequenas. A primeira etapa cobre a estrutura compartilhada e as telas desta tabela. Em Clientes, a lista e o resumo usam os registros autorizados, e os filtros de busca e situação ficam na URL.

## Atualizações parciais e critérios de aceite

Use Razor Pages para manter a mesma URL e a mesma autorização do fluxo normal. Use HTMX nos controles que atualizam uma região da tela, como filtros de lista. Carregue a biblioteca local e versionada só nas páginas que adotarem esse padrão. A região parcial e a página completa devem usar a mesma marcação Razor.

- Abra a página por URL direta e use teclado. Confira foco visível, ordem dos controles, estado selecionado e retorno ao registro certo.
- Confira a 320, 390 e 1.440 px. As ações principais ficam acessíveis sem rolagem horizontal. O conteúdo e os botões devem acomodar títulos longos e estados vazios.
- Confirme que a ação atualiza só a região relevante e mantém a URL utilizável ao copiar, recarregar ou voltar. Links e formulários comuns continuam disponíveis quando JavaScript está desativado. Evite substituir um formulário com dados em edição por uma atualização em segundo plano.
- Durante a atualização, informe que a operação está em andamento. Em caso de falha, mantenha a lista anterior e informe como tentar novamente. Valide também a sessão expirada e duas mudanças rápidas de filtro.
- Mantenha a autorização e a validação no servidor. Desative o cache de histórico do HTMX para as telas autenticadas e entregue respostas privadas sem cache. Downloads, login e sessão de vídeo usam seus fluxos próprios.

**Fluxo de referência:** no escritório, abra **Clientes → Solicitações** e alterne entre **Todas** e **Admissões**. A navegação e o cabeçalho ficam no lugar, o filtro selecionado aparece na URL e a lista mantém o contexto após erro. Valide o mesmo fluxo com JavaScript desativado.
