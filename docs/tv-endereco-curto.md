# Endereço curto da TV da Tati

O endereço `https://tv.tatimegahair.com.br` redireciona para `https://simulador.tatimegahair.com.br/tv`. O navegador da TV continua no mesmo serviço que recebe o código digitado no tablet.

## Publicação

1. Atualize o contêiner Web com a master que contém esta alteração.
2. No Cloudflare Tunnel que publica o Simulador, adicione o hostname público `tv.tatimegahair.com.br`.
3. Use o mesmo serviço de origem do hostname `simulador.tatimegahair.com.br`. Na instalação Windows existente, o Web usa a porta 5180. Preserve o cabeçalho Host recebido para que a aplicação reconheça o endereço curto.
4. No Tunnel gerenciado pelo painel, a criação do hostname também prepara a entrada DNS. Se o Tunnel for gerenciado pelo arquivo local, adicione a regra de ingress antes da regra final e crie a entrada DNS para o mesmo Tunnel. O identificador deve ser o do Tunnel existente.
5. Abra o endereço curto numa rede externa e confira se ele leva à tela que mostra o código da TV.
6. Abra o Simulador no tablet, digite o código em **Espelhar na TV** e confirme o pareamento.
7. Salve a tela nos favoritos do navegador da TV.

O código do repositório prepara o redirecionamento na aplicação. O DNS, a regra do Tunnel e a publicação do contêiner precisam estar ativos para o subdomínio responder.
