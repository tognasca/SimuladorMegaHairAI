const assert = require('node:assert/strict');
const { chromium } = require('playwright');

(async () => {
    const browser = await chromium.launch({ headless: true });
    try {
        const page = await browser.newPage();
        page.setDefaultTimeout(20000);
        const curto = await page.request.get('http://127.0.0.1:5180/',
            { headers: { Host: 'tv.tatimegahair.com.br' }, maxRedirects: 0 });
        assert.equal(curto.status(), 302);
        assert.equal(curto.headers().location, 'https://simulador.tatimegahair.com.br/tv');
        const inicio = await page.request.get('http://127.0.0.1:5180/', { maxRedirects: 0 });
        assert.equal(inicio.status(), 200);
        const telaTv = await page.request.get('http://127.0.0.1:5180/tv');
        assert.equal(telaTv.status(), 200);
        assert((await telaTv.text()).includes('salao-tv.js'));
        await page.goto('http://127.0.0.1:5180/login?retorno=/admin/saloes');
        await page.locator('input[type=email]').fill('admin@example.com');
        await page.locator('input[type=password]').fill('TesteCI-12345678!');
        await page.getByRole('button', { name: 'ENTRAR', exact: true }).click();
        await page.getByRole('button', { name: 'Cadastrar salão' }).waitFor();
        for (const width of [360, 768, 1280]) {
            await page.setViewportSize({ width, height: 900 });
            assert(await page.getByRole('heading', { name: 'Salões', exact: true }).isVisible());
            await page.getByRole('button', { name: 'Cadastrar salão' }).click();
            await page.locator('#salao-nome').fill('Teste da tela ' + width);
            await page.locator('#salao-identificador').fill('tela-' + width);
            await page.locator('#salao-responsavel').fill('Operador da tela');
            await page.locator('#salao-email').fill('tela@example.com');
            await page.locator('#salao-whatsapp').fill('5511999999999');
            await page.getByRole('button', { name: 'Salvar cadastro', exact: true }).click();
            await page.getByText('Cadastro salvo.', { exact: true }).waitFor();
            await page.getByRole('cell', { name: 'Teste da tela ' + width, exact: false }).waitFor();
            await page.reload();
            await page.getByRole('cell', { name: 'Teste da tela ' + width, exact: false }).waitFor();
        }

        const anonimo = await browser.newPage({ viewport: { width: 768, height: 1024 } });
        await anonimo.goto('http://127.0.0.1:5180/captura');
        await anonimo.getByLabel('Código da TV').waitFor();
        assert.equal(await anonimo.getByRole('link', { name: 'Entrar para espelhar na TV' }).count(), 0);

        for (const tablet of [page, anonimo]) {
            for (const width of [360, 768, 1024, 1280]) {
                await tablet.setViewportSize({ width, height: 1024 });
                // Confirma o pareamento tanto com conta quanto sem login.
                await tablet.goto('http://127.0.0.1:5180/captura');
                await tablet.getByLabel('Código da TV').waitFor();
                assert(await tablet.getByRole('button', { name: 'Parear TV', exact: true }).isVisible());
                await tablet.getByLabel('Código da TV').fill('000000');
                await tablet.getByRole('button', { name: 'Parear TV', exact: true }).click();
                await tablet.getByText('Código inválido, usado ou expirado. Confira o código na TV.', { exact: true }).waitFor();
                const resposta = await tablet.request.post('http://127.0.0.1:5180/salao-tv/sessao');
                assert.equal(resposta.status(), 200);
                const sessao = await resposta.json();
                await tablet.getByLabel('Código da TV').fill(sessao.codigo);
                await tablet.getByRole('button', { name: 'Parear TV', exact: true }).click();
                await tablet.getByText('TV conectada', { exact: true }).waitFor();
                const tela = await tablet.request.get('http://127.0.0.1:5180/salao-tv/tela',
                    { headers: { 'X-Salao-TV': sessao.chave } });
                assert.equal(tela.status(), 200);
                await tablet.getByRole('button', { name: 'Encerrar atendimento na TV' }).click();
                await tablet.getByLabel('Código da TV').waitFor();
                const encerrada = await tablet.request.get('http://127.0.0.1:5180/salao-tv/tela',
                    { headers: { 'X-Salao-TV': sessao.chave } });
                assert.equal(encerrada.status(), 404);
            }
        }
        await anonimo.close();
        console.log('Pareamento sem login e com conta, código inválido e encerramento da TV aprovados.');

        console.log('Login, cadastro pela tela e persistência aprovados em 360, 768 e 1280 pixels.');
    } finally {
        await browser.close();
    }
})().catch(error => { console.error(error); process.exitCode = 1; });
