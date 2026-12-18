# Distribuição e verificação dos acessos

Compartilhe apenas o endereço inicial do simulador. A cliente escolhe “Quero experimentar meu novo visual”. A equipe escolhe “Acesso profissional” para entrar ou retomar o painel. No login, “Trabalho em outro salão” abre a busca de unidades. A gestão da rede fica em “Administração da rede” para contas autorizadas. A tabela abaixo preserva os endereços para suporte e campanhas.

| Público | Endereço | Uso |
| --- | --- | --- |
| Cliente | /experience | Identificação, saldo, Pix, fotos, recuperação e orçamento |
| Instagram ou WhatsApp | /experience/instagram ou /experience/whatsapp | Entrada com origem. Para campanhas use o convite gerado em /comercial |
| Equipe presencial | /equipe | Login, câmera, pareamento, clientes e histórico do salão |
| Tati | /comercial | Atendimentos, links, QR, promoção e envio de orçamento |
| Operação | /painel-piloto e /configurar-orcamento | Indicadores, operação e preços conforme permissão |
| Responsável pela rede | /admin/saloes | Associar o identificador estável ao endereço HTTPS exclusivo da unidade |
| Outra unidade | /parceiros | Informar o identificador ou usar /parceiros/identificador. Conferir o domínio antes de prosseguir |

A página inicial e os atalhos do aplicativo encaminham a cliente para o fluxo online. A rota /captura permanece disponível para compatibilidade com o salão e a TV. A API exige crédito pago para uma nova geração pública. A equipe autenticada trabalha em modo presencial. Um link de parceiro não transfere senha, saldo ou sessão. O cadastro administrativo não provisiona um novo servidor. Cada unidade precisa de uma instalação independente, com banco, armazenamento, chaves e domínio próprios. O endereço do parceiro deve servir /login e /experience.

## Cobertura dos critérios do prompt

| Critérios | Evidência e limites |
| --- | --- |
| 1–3, 12, 14 | Cadastro, WhatsApp, Instagram, recuperação e saldo zero em scripts/experience-smoke.cjs. O teste abre os endereços diretamente, sem enviar mensagens. |
| 4–9, 28–30 | PostgreSQL descartável, testes de créditos e Pix com respostas simuladas. A confirmação bancária e entrega pública do webhook exigem credenciais e rota pública. |
| 10–11, 13, 15–19, 26–27 | Há testes de componentes e de estorno. Falta validar um ciclo real de IA, download, compartilhamento consentido, expiração e remoção física de ponta a ponta. |
| 20, 31–33 | Testes de regras, preço simulado e opção automática. Falta homologar MegaHairPro real, retentativas completas e promoção com compra real. |
| 21–25 | scripts/areas-smoke.cjs, scripts/testar-tela-saloes.cjs, scripts/camera-retrato.cjs e scripts/testar-comparador.cjs. A simulação de navegador não substitui aparelhos reais nem duas instalações independentes. |

## Publicação e retorno

Nenhuma migração nova nesta revisão. A versão anterior é aaeb10c. Antes da publicação, conferir as referências das imagens, as variáveis do Compose e o banco. Nesta revisão visual, a API permanece na versão anterior. Publicar apenas a Web com a etiqueta entrada2 com docker compose up -d --no-deps --no-build, usando o mesmo projeto e arquivo de ambiente de produção. Conferir os volumes, as respostas HTTP e a autenticação. Para retornar, marcar novamente a imagem simulador-experience-web:areas-final com a etiqueta simuladormegahairai-web:latest e recriar somente a Web. Preservar o PostgreSQL e os volumes.
