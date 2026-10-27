# ADR 0009 — Armazenamento local de documentos no desenvolvimento

**Status:** aceita para desenvolvimento; proibida como solução final de produção  
**Data:** 18 de outubro de 2026

## Contexto

A v0.2 precisa validar recebimento, classificação, versões, entrega e isolamento antes da escolha
do provedor definitivo. Gravar conteúdo no PostgreSQL aumentaria o banco transacional e acoplaria
o domínio à estratégia física. Usar desde já um serviço externo acrescentaria credenciais e custo
antes de o fluxo operacional estar estabilizado.

## Decisão

O caso de uso depende de `IClientDocumentStorage`. O primeiro adaptador grava arquivos em volume
Docker local, fora da imagem, usando chave aleatória. O PostgreSQL guarda metadados, SHA-256,
autoria, versões e histórico; nunca usa o nome original como caminho.

São aceitos somente PDF, PNG e JPEG de até 10 MB. O adaptador compara extensão, MIME declarado e
assinatura do conteúdo. Downloads passam novamente pelas regras de escritório, cliente, contato e
versão entregue. Versões e atividades persistidas são imutáveis na aplicação.

## Consequências

- o fluxo pode ser testado sem fornecedor externo;
- o contrato permite trocar o adaptador sem alterar o domínio;
- o volume local exige preservação explícita durante os testes;
- dados reais continuam proibidos;
- produção exige armazenamento criptografado, varredura antimalware, retenção, backup,
  restauração e observabilidade antes do piloto.

