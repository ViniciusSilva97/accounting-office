# ADR 0024 — Remoção persistente e liberação de quota

Data: 18/11/2026. Estado: aceito para homologação local. Evolui ADRs 0022/0023 e #173.

Separar o pedido de remoção dos recibos imutáveis de captura/finalização. O pedido bloqueia
novas leituras/concessões imediatamente; a limpeza física pode ser retomada. Administrador
confirma a remoção manual. Expiração por idade é opt-in da instalação e permanece false.

Finalização e limpeza compartilham o advisory lock dedicado por captura; alterações de quota
mantêm a chave transacional existente. Leases compartilhados de arquivo protegem I/O ativo
independentemente da sessão PostgreSQL, e a limpeza testa/exige lease exclusivo. Controles
fora da árvore removida permanecem estáveis; marcador permanente impede escritores atrasados.
Falha de exclusão mútua, arquivos desconhecidos ou links simbólicos não liberam quota.

Excluir bytes antes de confirmar RemovedAt. Até esse commit, a reserva permanece conservadora.
Quota passa a excluir somente capturas/jobs com remoção concluída; não reduz ReservedBytes nem
reescreve recibos. Conclusão/pedido/autoria são protegidos nas duas formas de SaveChanges.
Down com qualquer pedido é proibido para não reabrir acessos ou perder auditoria.

Não oferece recuperação de mídia já excluída, revogação de bytes entregues ou exclusão dos
backups. Exige volume local privado, atualização sem versões antigas concorrentes e posterior
homologação de restauração real. Operação e limites: [retenção](../recording-retention.md).
