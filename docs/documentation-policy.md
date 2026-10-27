# Política de documentação

## Objetivo

Manter produto, operação e continuidade técnica sincronizados. Nenhuma funcionalidade será
considerada pronta quando seu comportamento tiver mudado e a documentação afetada permanecer
desatualizada.

## Três trilhas obrigatórias

| Trilha | Público | Conteúdo obrigatório |
| --- | --- | --- |
| Usuário | equipe e usuários autorizados | procedimentos, permissões, fluxos, mensagens, limitações e contingência |
| Desenvolvedor | manutenção técnica | arquitetura, ambiente, Docker, comandos, decisões, banco, testes, implantação e solução de problemas |
| IA | agentes autorizados de desenvolvimento | estado atual, decisões vigentes, próximo incremento, restrições e arquivos canônicos |

Arquivos de entrada:

- usuário: [`docs/user/README.md`](user/README.md);
- desenvolvedor: [`docs/developer/README.md`](developer/README.md);
- IA: [`docs/ai-context/current-state.md`](ai-context/current-state.md).

## Regra de atualização

Toda issue e pull request deverá avaliar as três trilhas:

1. comportamento visível mudou? Atualizar a documentação de usuário;
2. instalação, arquitetura, API, banco, segurança ou operação mudou? Atualizar a documentação de
   desenvolvedor;
3. estado, decisão, restrição ou próximo passo mudou? Atualizar o contexto de IA;
4. nenhuma trilha foi afetada? Registrar justificativa no pull request.

## Responsabilidade

- o autor da mudança atualiza a documentação;
- o revisor verifica consistência entre código, testes e documentação;
- releases não são publicadas com documentação pendente;
- instruções obsoletas devem ser corrigidas ou removidas, não apenas complementadas;
- informações sensíveis, credenciais e dados reais nunca entram na documentação versionada.

## Controle de versão

- decisões arquiteturais permanentes usam ADRs;
- mudanças funcionais entram no changelog;
- guias indicam a versão à qual se aplicam;
- documentos canônicos devem apontar para fontes oficiais quando tratarem de regras externas;
- o contexto de IA registra a data da última atualização e a próxima ação recomendada.

## Critério de aceite documental

Uma entrega está documentalmente pronta quando um usuário consegue executar o fluxo, um
desenvolvedor consegue manter ou implantar a mudança e uma IA autorizada consegue continuar o
trabalho sem inferir decisões já tomadas.

