# Análise de arquivos empresariais

A Central de Arquivos e Validações possui uma primeira versão operacional na PR #22.

## Como testar

1. use somente um arquivo fictício ou sanitizado;
2. no escritório, abra um cliente, entre em **Documentos** e selecione
   **Analisar XML e arquivos empresariais**; ou, no portal do cliente, abra
   **Documentos e arquivos**;
3. envie XML, TXT, CSV, OFX, AFD, AEJ, REM ou RET com até 10 MB;
4. confira o estado, o formato detectado e os achados;
5. acesse o outro painel e confirme que o arquivo está disponível para o mesmo cliente;
6. baixe o original e confirme que ele foi preservado.

XML bem-formado é reconhecido pelo adaptador genérico e recebe o achado
`XML_STRUCTURE_VALID`. XML malformado, com DTD ou entidade externa termina em **Falha controlada**.
Arquivos textuais que ainda não possuem adaptador ficam em **Formato ainda não suportado**, sem
serem descartados.

O escritório e os contatos ativos do cliente usam o mesmo histórico isolado por cliente. Um arquivo
enviado em qualquer um dos painéis fica disponível no outro. O envio repetido do mesmo conteúdo
para o mesmo cliente é idempotente: o sistema reapresenta o registro existente e elimina a cópia
física redundante.

## Limites atuais

- o adaptador genérico confirma apenas a estrutura XML;
- ainda não valida schemas nem regras fiscais de NF-e;
- não consulta SEFAZ;
- não altera XML assinado;
- não corrige arquivos automaticamente;
- processamento em lote e fila durável serão adicionados antes de concluir a issue #21.

Arquivos reais de clientes não devem ser usados até a revisão de segurança e o ambiente de piloto.
