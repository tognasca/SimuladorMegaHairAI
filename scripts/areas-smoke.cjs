const assert = require('node:assert/strict');
const {chromium}=require('playwright');
(async()=>{
 const base='http://127.0.0.1:55499',api='http://127.0.0.1:55498/api';
 const b=await chromium.launch({channel:'msedge',headless:true});
 try {
  const p=await b.newPage({viewport:{width:390,height:844},isMobile:true,hasTouch:true});
  p.setDefaultTimeout(50000);
  await p.route('**/*',r=>new URL(r.request().url()).hostname==='127.0.0.1'?r.continue():r.abort());
  const errors=[];
  p.on('pageerror',e=>errors.push(e.message));
  const largura=async()=>assert(await p.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1),p.url());
  for(const rota of ['/equipe/acessos','/admin/saloes','/clientes','/experience/atendimentos']){
   assert.equal((await p.request.get(api+rota)).status(),401,rota);
  }
  await p.goto(base);
  await p.locator('.live-cta').waitFor();
  for(const width of [320,390,768,1366]){
   await p.setViewportSize({width,height:740});
   await largura();
   if(process.env.TEST_PREVIEW && width===390) await p.screenshot({path:'../inicio-390.png'});
   assert.deepEqual(await p.locator('main a:visible').allTextContents().then(items=>items.map(t=>t.trim())),['Quero experimentar meu novo visual','Acesso profissional']);
   assert((await p.locator('.porta-equipe').boundingBox()).y<700);
  }
  await p.setViewportSize({width:390,height:844});
  assert.equal(await p.locator('.live-cta').getAttribute('href'),'/experience');
  assert.equal(await p.locator('a[href^="/captura"]').count(),0);
  await p.locator('.live-cta').click();
  await p.getByLabel('Primeiro nome').waitFor();
  assert.equal(await p.locator('a[href="/equipe"],a[href="/admin/saloes"],a[href="/parceiros"]').count(),0);
  await largura();
  console.log('Início, cliente e isolamento anônimo OK');
  await p.goto(base);
  await p.getByText('Acesso profissional').click();
  await p.getByText('Trabalho em outro salão').click();
  await p.getByLabel('Identificador do salão').fill('sem-link');
  await p.getByText('Consultar salão').click();
  await p.getByText(/Salão sem link/).waitFor();
  await p.getByLabel('Identificador do salão').fill('Parceiro-Teste');
  await p.getByText('Consultar salão').click();
  await p.getByText('Sou da equipe',{exact:true}).waitFor();
  await largura();
  assert.equal(await p.getByText('Sou da equipe',{exact:true}).getAttribute('href'),'https://parceiro.example.invalid/login');
  assert.equal(await p.getByText('Sou cliente',{exact:true}).getAttribute('href'),'https://parceiro.example.invalid/experience');
  assert.deepEqual(await (await p.request.get(api+'/parceiros/parceiro-teste')).json(),{url:'https://parceiro.example.invalid'});
  console.log('Parceiro válido e inexistente, destinos e privacidade OK');
  await p.goto(base);
  await p.getByText('Acesso profissional').click();
  await p.locator('input[type=email]').fill('teste@example.invalid');
  await p.locator('input[type=password]').fill(process.env.EXPERIENCE_TEST_PASSWORD);
  await p.locator('button[type=submit]').click();
  await p.getByText('Sair da equipe').waitFor();
  await largura();
  await p.getByText('Novo atendimento presencial').waitFor();
  if(process.env.TEST_PREVIEW) await p.screenshot({path:'../painel-390.png'});
  for(const href of ['/clientes','/historico','/captura','/comercial','/painel-piloto','/configurar-orcamento','/salao-tv.html']){
   assert.equal(await p.locator('.entradas a[href="'+href+'"]').count(),1,href);
  }
  await p.getByText('Novo atendimento presencial').click();
  await p.getByRole('button',{name:'Tirar selfie'}).waitFor();
  await p.locator('a[href="/equipe"]').click();
  await p.getByText('Administração da rede').click();
  await p.locator('a[href="/admin/saloes"]').waitFor();
  await p.locator('a[href="/painel-piloto"]').click();
  await p.getByText('Pix confirmados · total').waitFor();
  await p.getByText('Meu painel',{exact:false}).first().click();
  await p.getByText('Mais opções').click();
  await p.getByText('Configurações do simulador').click();
  await p.locator('#piloto-publico').waitFor();
  assert.equal(await p.getByText('Pix confirmados · total').count(),0);
  await p.goto(base);
  await p.getByText('Acesso profissional').click();
  await p.getByText('Sair da equipe').waitFor();
  await p.reload();
  await p.getByText('Sair da equipe').click();
  await p.locator('.live-cta').waitFor();
  await p.goto(base+'/equipe');
  await p.locator('input[type=password]').waitFor();
  assert.equal(await p.locator('.entradas a[href="/comercial"]').count(),0);
  assert.deepEqual(errors,[]);
  console.log('Equipe, gestão, persistência e saída OK');
 }finally{await b.close()}
})().catch(e=>{console.error(e.message);process.exitCode=1});
