# Tati Mega Hair Experience 2027

## Referência de homologação de 16/12/2026

Branch local `codex/experience-2027`, iniciada em `7ac5129`. A pasta original contém mudanças do salão ainda não consolidadas. A cópia incorpora a Home, a PWA, a TV e o motor configurado para gpt-image-2.5-sunburst. Os commits locais são `5f59144`, `06984b4` e `e5f086b`. As mudanças posteriores, inclusive a câmera, ficam na árvore de trabalho. Este registro descreve a etapa anterior ao merge da câmera e à publicação comercial.

## Operação

- Use `/experience`, `/experience/instagram` e `/experience/whatsapp`. O primeiro acesso pede nome, WhatsApp e aceite. A identificação se baseia na posse da carteira. Para acessar em outro dispositivo, gere o código de uso único no aparelho já identificado. Ele expira em dez minutos. O número sozinho não abre o histórico.
- Em `/comercial`, a operadora gerencia campanhas, pacotes, orçamento e contratação. A flag começa ligada. Quando desligada, a API mantém o preço no painel até o envio explícito. A entrega é feita no histórico privado do simulador. Marcar uma venda e resgatar desconto exige confirmação da operadora.
- A promoção começa desligada. Quando ativa, vale para novas compras elegíveis, uma compra por contratação, limitada ao valor do serviço. Os créditos pagos vencem em 30 dias. A configuração de horas vale para novas imagens online. Não subtraia novamente um benefício que já entrou no preço final.
- No celular, use o oval como referência do rosto. A prévia e a foto usam o centro do sensor em 3:4. Em 1×, um sensor horizontal 1920×1080 fornece 810×1080 sem barras. As opções 1,2× e 1,5× fazem recorte digital. A selfie é espelhada apenas na visualização. A galeria conserva seu formato.
- A instalação continua isolada por salão, com banco, segredos e arquivos próprios. A configuração padrão usa o registro da Tati. Para outra instalação, configure `Experience__SalaoId` com o UUID existente naquela base e cadastre seus pacotes.

## Configuração externa

Defina os segredos apenas no ambiente confiável. Para o Compose principal, use `PILOTO_OPERADOR_EMAIL`, `CREDITOS_ATIVO`, `MERCADOPAGO_ACCESS_TOKEN`, `MERCADOPAGO_WEBHOOK_SECRET` e `MERCADOPAGO_COLLECTOR_ID`. Cadastre o evento de pagamentos no Mercado Pago com o endpoint HTTPS público da API em `/api/creditos/webhook`. Confira o [procedimento do Mercado Pago](https://www.mercadopago.com.br/developers/pt/docs/your-integrations/notifications/webhooks). Para homologação use exclusivamente o ambiente de teste.

O cálculo atual usa a tabela do simulador e sua sincronização. A opção `MEGAHAIRPRO_CONSULTAR_PRECO=true` requer `MEGAHAIRPRO_BASE_URL` HTTPS e usa o contrato de preço encontrado no MegaHairPro. Ele não representa opcionais adicionais. Nesses casos a integração direta retorna sob consulta. A opção padrão é manter a tabela.

`EXPERIENCE_DESTINO_EVENTOS` e `EXPERIENCE_CHAVE_EVENTOS` habilitam a entrega dos eventos de oportunidade e agendamento a um receptor HTTPS configurado pelo salão. A fila envia identificadores e tipo, sem fotos ou telefone. O receptor deve conferir o HMAC SHA-256 hexadecimal do corpo em `X-Experience-Signature` e deduplicar por `Idempotency-Key`. A fila não garante entrega de mensagens pelo WhatsApp.

`EXPERIENCE_LIMITE_PROFISSIONAL`, `EXPERIENCE_LIMITE_SALAO` e `EXPERIENCE_TETO_DIARIO` controlam as tentativas por dia. Zero desativa cada limite. Configure o custo estimado por geração no painel antes de ativar o teto. Informe taxa e margem em percentuais pelas variáveis `EXPERIENCE_TAXA_PERCENTUAL` e `EXPERIENCE_MARGEM_MINIMA`.

## Matriz de validação

| Fluxo | Evidência e limite |
|---|---|
| Entrada por Instagram, retorno pelo WhatsApp, captura e largura móvel | Playwright no Edge com viewport de 390 px. Sem validação em aplicativo nativo |
| Recuperação | Dois contextos de navegador e tentativa de reutilizar código rejeitada |
| Pacotes e campanhas | PostgreSQL descartável, convite único, bônus e desconto percentual. QR Code aberto no navegador |
| Pix e carteira | Respostas simuladas, assinatura, valor divergente, duplicidade, reservas concorrentes, estorno e expiração. Sem cobrança real |
| Orçamento | PostgreSQL e Playwright verificaram manual, automático, persistência e contratação. Sem envio externo |
| Privacidade | Verificações de carteira, exclusão lógica e rotina de limpeza em banco de teste. Revisar retenção física, arquivos órfãos e outras rotas antes de publicar |
| MegaHairPro | Teste de preço com cliente HTTP simulado. Sem homologação do provedor |
| Câmera | Testes JavaScript da geometria e desenho da prévia/captura. Pendente comparação física com câmera frontal e traseira |
| Docker | As duas imagens de validação foram montadas em etapas intermediárias. Reconstruir a partir dos arquivos finais |

## Validação e implantação

As migrations são executadas na inicialização da API. As versões 20261216010000, 20261216020000, 20261216030000 e 20261216040000 adicionam respectivamente estrutura comercial, validade e fila, campanhas e recuperação. O teste de banco só aceita uma base descartável chamada experience_test em 127.0.0.1.

```powershell
dotnet test SimuladorMegaHair.Tests
node --test SimuladorMegaHair.Tests/camera.test.cjs SimuladorMegaHair.Tests/pix.test.cjs
docker build -f Dockerfile.api -t simulador-experience-api:candidato .
docker build -f Dockerfile.web -t simulador-experience-web:candidato .
```

Para executar `node scripts/experience-smoke.cjs`, use exclusivamente API e Web de teste em 127.0.0.1 nas portas 55498 e 55499, banco descartável, Edge e Playwright. O usuário fictício teste@example.invalid requer senha definida em EXPERIENCE_TEST_PASSWORD. O script altera e restaura a flag e cria um convite de teste.

Antes de publicar, valide as configurações e os backups, guarde os identificadores das imagens anteriores e reproduza o fluxo em uma instância de homologação. Depois da validação e da autorização para o ambiente de destino, o comando de atualização para o Compose principal é `docker compose up -d --no-deps --build api web`. Não execute na instalação em uso durante a validação. Não remova volumes.

Para reverter, retorne o código e as imagens aos identificadores anteriores e use `docker compose up -d --no-deps --no-build api web` com as referências anteriores já restabelecidas. Mantenha o esquema aditivo e os lançamentos. Pause compras durante a reversão e confira pagamentos pendentes e saldos antes de reabrir. O servidor antigo não aplica as políticas novas de privacidade e desconto. Mantenha o acesso público restrito até conferir esses pontos.

## Lacunas antes da liberação

Ainda não estão completos o cadastro e a deduplicação de clientes, a consulta de estoque e a confirmação de agenda no MegaHairPro, as notificações oficiais em WhatsApp e SocialAutomation, a gestão de segredos pela interface, a conciliação de custo real da IA, os alertas operacionais e a cobertura integral dos 33 critérios. Faltam validar pagamentos no sandbox oficial, transferência entre salões, descarte físico e fotos em aparelhos reais. O build local avisa sobre licença do ImageSharp, analisador do OpenCV e nulabilidade. Não há evidência de publicação em produção.
