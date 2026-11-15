# 0020 — Estudo de reuniões em grupo e gravação própria

Status: proposta, apoiada por spike isolado. Não substitui a implantação atual da ADR 0019.

O responsável solicitou estudar uma evolução própria em .NET, com reaproveitamento de código,
participantes cadastrados da empresa/escritório e gravações para assistir/baixar no histórico.
A solução atual foi homologada localmente para duas pessoas, com teste físico relatado pelo
responsável; o acesso HTTPS Windows/Android também foi confirmado. Não há gravação no produto.

Propor desenvolvimento incremental: gates de participantes em Domain/Application/Infrastructure,
grupo pequeno no WebRTC existente e composição/gravação no desktop do atendente via APIs nativas,
com streaming HTTP ao backend .NET e armazenamento privado independente dos documentos fiscais.
Limite de quatro participantes é hipótese de spike e não capacidade já homologada.

O protótipo automatizado grava canvas e duas fontes sintéticas de áudio, verifica reprodução e
presença dos dois tons. Não valida uma reunião em grupo, upload .NET ou recuperação de falhas.
Nenhuma rota de gravação ou permissão de convidado foi habilitada nesta entrega.

Antes de implementar, seguir docs/group-video-and-recording-study.md: convites e admissão
individual, autorização histórica separada do gate de sala ao vivo, gravação explicitamente
confirmada, upload idempotente, quotas, finalização e estado de interrupção real.
Não basta permitir um terceiro connectionId no registro atual.

Não desenvolver um SFU C# do zero como pré-requisito. Existem componentes com uso comercial
compatível, sujeitos às respectivas licenças; avaliar novamente se capacidade ou gravação
independente do navegador exigirem servidor de mídia. Separar biblioteca, serviço hospedado
e custo de infraestrutura. A escolha final depende das medições e dos requisitos de operação.

Aceitar a proposta de implementação somente após os critérios de dispositivo, isolamento e
capacidade documentados; a ADR 0019 permanece a referência da funcionalidade em uso.
