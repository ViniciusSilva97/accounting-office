# ADR 0008 — Recuperação de senha e continuidade de acesso

- **Estado:** aceita
- **Data:** 18 de outubro de 2026

## Contexto

Membros do escritório e contatos externos usam ASP.NET Core Identity, mas não possuíam um caminho
seguro para recuperar uma senha esquecida. Códigos de recuperação do MFA não substituem a senha. O
ambiente de desenvolvimento também precisa funcionar antes da contratação de um provedor de
e-mail, sem publicar tokens na interface ou nos logs.

## Decisão

- usar o token nativo de redefinição do ASP.NET Core Identity com validade de 30 minutos;
- responder da mesma forma para conta existente ou desconhecida;
- persistir as chaves do Data Protection em volume fora da imagem do contêiner;
- entregar mensagens em arquivo privado apenas em desenvolvimento e por SMTP nos demais ambientes;
- renovar o `security stamp` durante a redefinição e validá-lo em todas as requisições autenticadas;
- registrar solicitação e conclusão em uma trilha de segurança acrescentável, sem senha ou token;
- disponibilizar um comando interativo no servidor para recuperação emergencial de membros internos;
- nunca aceitar a nova senha como argumento, variável de ambiente ou conteúdo de log.

## Consequências

- reiniciar o contêiner não invalida links ainda dentro do prazo;
- um link usado deixa de funcionar depois que a senha e o `security stamp` mudam;
- sessões existentes são recusadas na próxima requisição;
- produção depende de SMTP e de armazenamento protegido para credenciais e chaves;
- contatos externos continuam sujeitos ao MFA após redefinir a senha;
- o comando emergencial exige acesso ao shell do servidor e não atende identidades externas.

