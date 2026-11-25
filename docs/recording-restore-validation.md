# Restauração dirigida de gravações

## Recuperação nativa e dados de SLA (#204/PR #205)

O mesmo cenário dirigido também verifica compromissos ativos/cumpridos/descumpridos/cancelados,
campos e auditoria idênticos após restaurar, consulta HTTP, retomada e resultados protegidos.
[Harness nativo](native-recovery-validation.md) executa pg_dump/pg_restore e cópia de arquivos
em PostgreSQL descartável, com TRX obrigatório aprovado. A publicação local não comprova a
imagem Docker; o procedimento Docker e os aceites de implantação abaixo continuam próprios.


Esta entrega acrescenta uma verificação obrigatória no CI com PostgreSQL, volumes Docker,
metadados reais do modelo e mídia WebM sintética decodificada. Usa os comandos operacionais
existentes de backup/restore; não cria uma rota pública de restauração nem altera a instalação.

## O que é comprovado

O fixture prepara uma empresa, usuários, atendimento encerrado, termos, confirmações, blocos,
resultados de validação e concessões. Há seis capturas, incluindo:

| Caso | Estado esperado após restaurar |
| --- | --- |
| Disponível | cliente autorizado assiste por range; download segue negado quando só assistir foi liberado |
| Removida | arquivos ausentes, auditoria/recibos preservados e marcador impede escrita atrasada |
| Remoção pendente | novos acessos bloqueados; arquivos/quota permanecem até retomar a limpeza |
| Acesso revogado | o contato não recupera acesso pela restauração |
| Envio completo aguardando validação | aguarda quota e depois finaliza normalmente, mesmo após o fim da sala |
| Envio interrompido | blocos não reproduzíveis e reserva de segurança são preservados na cópia |

Outro cliente com sessão válida não acessa a gravação por troca de ID. O administrador
baixa bytes idênticos aos originais. Termos, concessões, recibos e marcos de remoção não
são recriados por inferência: são restaurados do pg_dump.

A prova de quota usa a admissão real na finalização com um orçamento válido de 8 MiB:
antes de limpar o pedido pendente, o job é adiado por quota sem consumir tentativa;
depois da limpeza, consegue validar a mídia. Isso verifica simultaneamente que a remoção
concluída já deixou de ser cobrada e que a pendente ainda não havia liberado crédito.

## Execução oficial, somente em ambiente descartável

Requer Docker/Compose, SDK .NET 10, Python 3 e FFmpeg/ffprobe no host de teste. Na raiz do
checkout, com a imagem já construída:

```bash
docker build --tag accounting-office:restore-test .
bash tests/recording-restore-smoke.sh accounting-office:restore-test
```

O harness cria dois projetos Compose com nomes aleatórios e prefixos exclusivos, bancos e
volumes próprios, e portas PostgreSQL aleatórias limitadas a 127.0.0.1. Credenciais são
fictícias e temporárias. Não utiliza o projeto habitual, não grava no .env e remove apenas
os seus projetos/volumes e arquivos temporários ao sair.

O fixture valida o nome/usuário do banco de teste e a conexão efetiva antes de resetar os
dados. A fábrica de testes substitui explicitamente o registro EF: trocar só uma chave
de configuração não garante trocar a conexão já capturada pelo registro da aplicação.

Fluxo executado:

1. Criar e finalizar os dados sintéticos, preparar concessões/revogação e dois pedidos de remoção.
2. Encerrar o TestServer de origem e todos os seus escopos, deixando os dados quiescentes.
3. Copiar a mídia preparada para o volume da origem descartável.
4. Executar `scripts/compose-backup.sh backup` e `restore`, incluindo checksum, pg_dump,
   pg_restore, mídia e controles de lease, com o web Docker parado.
5. Ler a cópia restaurada por outra instância TestServer, conectada exclusivamente ao banco
   e à mídia do destino; iniciar sessões de teste válidas e verificar acesso/range/download.
6. Retomar a limpeza pendente e a finalização adiada e verificar quota, marcadores e auditoria.

O teste usa serviços reais; não simula pg_dump, pg_restore, arquivos ou autorização HTTP.
As cópias para dentro/fora dos volumes permitem ao TestServer ler exatamente os arquivos
que passaram pelo restore operacional. Sessões são iniciadas após restaurar; este cenário
não promete reutilização de cookies antigos.

Na suíte .NET comum, o caso é marcado como skipped por depender desse harness. No job
Docker, a execução é obrigatória: a etapa recusa TRX ausente, caso pulado, filtro sem teste
ou resultado diferente de um cenário aprovado. O TRX é publicado como artefato do CI.

## Limites e homologação real

Essa evidência comprova recuperação funcional do conjunto em ambiente isolado, com dados
fictícios e mídia sintética. Não mede RPO/RTO, recuperação de uma instalação real, capacidade,
dispositivos, Internet, retenção contratual ou descarte de backups antigos.

Para homologação do operador, criar uma cópia da instalação, restaurar em projeto separado
com o web e a limpeza inicialmente parados, conferir o conjunto e registrar o resultado.
Usar o [guia de retenção](recording-retention.md) e o procedimento de backup existente;
não rodar o fixture de preparação manualmente sobre uma instalação de uso.

Os comandos Docker de atualização do produto permanecem iguais. A exclusão automática
continua desligada por padrão. A homologação operacional permanece na #173; dispositivos,
grupo/capacidade em #171/#172 e revisão geral de navegação adiada na #180.
