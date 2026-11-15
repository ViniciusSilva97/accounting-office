# Convidar participantes para o atendimento

A sala aceita o solicitante, o atendente responsável e até dois convidados cadastrados.
Nesta entrega, convidados usam chat e documentos autorizados. O vídeo continua exclusivo
do solicitante e do responsável; vídeo em grupo e gravação são entregas posteriores.

## Atualizar a instalação local

Na pasta habitual, mantendo o mesmo projeto Compose e os volumes existentes:

~~~powershell
git pull --ff-only
docker compose -f compose.yaml -f compose.https.lan.yaml up -d --build
~~~

A migration AddAppointmentParticipants acrescenta tabela e índices. As configurações de
HTTPS, CA e IPs continuam as mesmas; não é preciso reinstalar certificado nem apagar dados.

## Fluxo

1. Confirme o agendamento com a conta que será responsável pelo atendimento.
2. Na agenda do escritório, abra **Gerenciar participantes**. O botão também aparece na sala.
3. Selecione um contato ativo da empresa ou um integrante ativo do escritório com permissão
   de alteração sobre esse cliente. O responsável e o solicitante já estão incluídos.
4. Cada convidado entra com sua própria conta e abre **Meus convites para atendimento** na
   agenda, depois **Ver meu convite** e **Aceitar convite**.
5. O solicitante registra a chegada e o responsável inicia o atendimento pelo fluxo habitual.
6. Em Gerenciar participantes, o responsável usa **Admitir convidado** para cada convite aceito.
7. O convidado atualiza a página e usa **Entrar na sala**. A mensagem da sala explica o limite
   de vídeo. O chat e os downloads continuam sujeitos às suas permissões próprias.
8. **Revogar convite** retira o acesso do convidado. Encerrar/cancelar ou chegar ao fim do
   horário bloqueia a sala para todos.

A página de convites é atualizada manualmente pelo botão Atualizar participantes. O gate da
sala e o envio/download revalidam o acesso no servidor; a sala aberta detecta indisponibilidade
pela atualização periódica existente. Não há envio de email ou WhatsApp nesta entrega:
o convite aparece na agenda. O contato precisa já ter sua conta de portal habilitada;
convidar para a sala não cria usuário ou libera o portal.

Somente o responsável designado convida, admite e revoga. Um administrador convidado não
assume moderação. Aceitar o convite não permite entrar sem admissão individual. A admissão
geral do solicitante não admite automaticamente os demais convidados.

## Limites e histórico

- Até dois convites ativos por atendimento, além das duas pessoas principais.
- Repetir o mesmo pedido não duplica convite ou auditoria.
- Revogar libera a vaga, preservando os marcos. Um novo convite pode ser enviado com outro
  identificador; o convite revogado nunca é reativado.
- Os convidados veem seus próprios convites. O responsável vê todos e os candidatos elegíveis.
- Nenhum convidado pode iniciar/encerrar a chamada de outra pessoa, moderar o atendimento
  ou usar o hub de vídeo desta versão. Participação por vídeo será evoluída na issue #171.
- Não são liberados documentos internos ao cliente. Contato de outra empresa ou membro
  sem carteira não pode ser convidado.
- Auditoria registra convidar, aceitar, admitir e revogar com ator, tipo, empresa e convite.
  Os dados não incluem SDP/ICE ou credenciais de mídia.
- Depois do horário, o registro do convite permanece consultável por quem tem acesso atual;
  ele não reabre a sala. Gravação e histórico de mídia ainda não existem.

## Roteiro de validação

Teste um contato adicional e outro integrante do escritório. Confirme recusa antes do aceite
e antes da admissão, funcionamento do chat, restrição de arquivo interno, ausência do botão
de vídeo para convidados, revogação durante o uso e encerramento pelo responsável.
Teste também dois convites concorrentes e uma tentativa de terceiro convidado; nunca devem
existir mais de dois convites ativos.

O CI cobre ciclo Razor/antiforgery, identidades e escopos, capacidade concorrente, idempotência,
gate da sala/vídeo, documentos, auditoria, proteção de marcos e a migration preservando
agendamentos/conversas anteriores. A homologação em aparelhos reais continua necessária.
