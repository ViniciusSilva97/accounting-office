# ADR 0003 — Docker, documentação contínua e uso interno

## Status

Aceita em 14 de outubro de 2026.

## Contexto

O produto precisa ser reproduzível entre ambientes, continuar compreensível para usuários,
desenvolvedores e agentes de IA e permanecer restrito à operação de uma entidade contábil
parceira.

## Decisão

1. Docker será o caminho oficial de execução em desenvolvimento, testes, homologação e produção.
2. Toda mudança avaliará e atualizará três trilhas: usuário, desenvolvedor e IA.
3. O software será proprietário e licenciado exclusivamente para uso interno da entidade
   autorizada.
4. Redistribuição, sublicenciamento, venda e oferta a terceiros serão proibidos sem autorização.
5. Garantias, suporte, limites de responsabilidade e tratamento de dados serão complementados por
   contrato específico revisado juridicamente.

## Consequências

- pull requests terão checklist de Docker, licença e documentação;
- a documentação faz parte da definição de pronto;
- imagens não conterão segredos e deverão ser reproduzíveis;
- componentes de terceiros manterão suas próprias licenças;
- o repositório deverá ser privado para corresponder à finalidade interna;
- a publicação acidental do código não será tratada como concessão de licença aberta;
- a licença do repositório é minuta e não substitui contrato entre as partes.

