# Ativação e homologação do vídeo

A implementação atende o contato solicitante e o atendente designado, após admissão e durante
o horário do agendamento. Vem desativada. A entrega de código não ativa infraestrutura de mídia.

Para preparar HTTPS e TURN sem um serviço existente, consulte o
[perfil opcional de homologação](video-homologation-profile.md). Ele mantém vídeo desligado e
oferece TURN UDP/TCP em 3478; a configuração turns/TLS descrita abaixo é uma alternativa externa.

Para testar duas sessões no mesmo computador sem domínio ou certificados, use o
[perfil de vídeo localhost](local-video-testing.md). Ele é exclusivo de desenvolvimento e
não substitui a homologação de infraestrutura descrita abaixo.

## Ambiente suportado

- Uma instância do aplicativo. O estado de sinalização é local e efêmero; não usar réplicas ou
  distribuir participantes entre instâncias. Reiniciar o aplicativo exige reentrada na chamada.
- Origem HTTPS pública única e conexão segura no navegador. Configure REALTIME_PUBLIC_ORIGIN
  como a origem exata, sem barra final, caminhos ou parâmetros. O proxy precisa aceitar WebSockets
  em /api/video/hub e /api/live/hub, além dos transportes HTTP do SignalR.
- Serviço TURN sob sua administração ou compatível com TURN REST/coturn. Nenhum serviço público
  é usado automaticamente. O relay exige domínio público, conectividade e capacidade de banda.
- Navegador com WebRTC e microfone; câmera e compartilhamento de tela dependem do dispositivo.

## Preparar TURN

No coturn, habilite use-auth-secret, configure static-auth-secret com um segredo aleatório de pelo
menos 32 caracteres, configure realm e os certificados da instalação. O mesmo segredo precisa
estar no aplicativo. Gere-o no servidor, guarde-o no gerenciador de segredos/.env protegido e não
publique seu valor no repositório ou em logs. Mudanças desse segredo exigem coordenar os dois lados.

Prepare uma URL de relay como turns:turn.seudominio.com:5349?transport=tcp. As portas configuradas
de escuta e a faixa de portas de relay precisam ser liberadas no firewall/NAT da instalação. Se o
servidor estiver atrás de NAT, configure o mapeamento de IP externo conforme a documentação do TURN.
O app aceita até quatro URLs via configuração AppointmentVideo:TurnUrls; o Compose inicial expõe uma.

Configure quotas de usuários/alocações, limites de banda, bloqueio de destinos internos/loopback e
retenção de logs no TURN conforme sua rede. Verifique o relógio sincronizado nos dois serviços: a
credencial usa timestamp de expiração. A URL, realm, certificados e firewall não são provisionados
pelo aplicativo. Consulte a [documentação oficial](https://github.com/coturn/coturn/wiki/turnserver).

## Configurar o aplicativo

No ambiente de homologação, antes de ativar:

```dotenv
REALTIME_PUBLIC_ORIGIN=https://conecta.seudominio.com
APPOINTMENT_VIDEO_ENABLED=true
APPOINTMENT_VIDEO_TURN_URL=turns:turn.seudominio.com:5349?transport=tcp
APPOINTMENT_VIDEO_TURN_SECRET=<segredo-compartilhado-gerado-no-servidor>
```

Recrie o serviço web para carregar a configuração. Valores incompletos impedem o início quando
Enabled=true. O segredo não vai para o navegador; são emitidos username opaco e senha HMAC
temporária, com vencimento no fim do compromisso. A política ICE exige relay; falha do TURN não
troca silenciosamente para conexão direta. Não há gravação ou cópia de documentos no relay.

Para desativar novas chamadas, volte Enabled=false e recrie web. Isso desconecta sinalização e
os clientes param a captura quando detectam a interrupção. Chat, agenda e documentos permanecem
independentes. Não há migration nesta entrega.

## Homologar antes da produção

1. Use duas contas reais de teste, empresas fictícias e aparelhos em redes diferentes, por exemplo
   computador na internet fixa e celular nos dados móveis. Confirme o horário, registre a chegada
   e admita pelo responsável. Entre na chamada nos dois aparelhos.
2. Confira áudio nos dois sentidos, câmera, modo só áudio, silenciar/desligar, autoplay e permissões
   negadas. Verifique que câmera/microfone só começam após clique e param ao sair/navegar.
3. Compartilhe e pare a tela nos navegadores que suportam a função. Confira a liberação da captura
   ao sair, encerrar, perder acesso e ocorrer erro. Não considerar compartilhamento móvel garantido.
4. Envie mensagens e consulte/download de documentos durante a chamada. As atualizações não devem
   reiniciar o vídeo nem liberar versão interna para o cliente.
5. Tente outra aba/dispositivo, outro cliente/escritório e acesso antes da admissão. Confirme o
   bloqueio e que uma nova aba não substitui silenciosamente a chamada atual.
6. Interrompa a rede/relay, volte e entre novamente. Confira os avisos, a parada de captura após
   detectar perda do canal e a continuidade do chat. Reinicie web para testar descarte de sessões.
7. Revogue sessão, acesso ao portal, contato ou carteira durante a chamada; encerre o atendimento
   e teste o fim do horário. O servidor deve retirar os participantes autorizados anteriormente,
   inclusive sem novas mensagens/heartbeat. Reentrada deve ser negada conforme o motivo.
8. Confirme que a conexão selecionada é relay nas ferramentas WebRTC do navegador, revise banda,
   certificados e recursos do servidor e registre o resultado antes de ativar para clientes.

Os testes automatizados cobrem autorização, hub real, credenciais e comportamento com APIs de mídia
simuladas. Não substituem áudio/vídeo reais, compatibilidade de dispositivos ou validação do TURN.


