const assert = require('node:assert/strict');
const { chromium } = require('playwright');

(async () => {
    const browser = await chromium.launch({ headless: true });
    try {
        const page = await browser.newPage();
        page.setDefaultTimeout(20000);
        const amostra = await page.evaluate(() => {
            const canvas = document.createElement('canvas');
            canvas.width = 600;
            canvas.height = 900;
            const ctx = canvas.getContext('2d');
            ctx.fillStyle = '#bca18e';
            ctx.fillRect(0, 0, canvas.width, canvas.height);
            return canvas.toDataURL('image/png').split(',')[1];
        });
        for (const width of [360, 768, 1280]) {
            await page.setViewportSize({ width, height: 1024 });
            await page.goto('http://127.0.0.1:5180/captura');
            await page.waitForFunction(() => Boolean(document.getElementById('mh-arquivo')?._mhRef));
            await page.locator('#mh-arquivo').setInputFiles({
                name: 'amostra-cores.png', mimeType: 'image/png', buffer: Buffer.from(amostra, 'base64')
            });
            await page.getByRole('button', { name: 'Usar esta foto', exact: true }).click();
            const tamanho = page.getByRole('button', { name: '30 cm', exact: true });
            await tamanho.click();
            await tamanho.and(page.locator('[aria-pressed="true"]')).waitFor();
            await page.getByText('Entre o queixo e os ombros', { exact: true }).waitFor();
            assert.equal(await page.getByRole('img', { name: 'Referência de cabelo ondulado visto de costas com 30 cm', exact: true })
                .getAttribute('src'), 'images/comprimentos/30.webp');
            await page.getByRole('button', { name: 'Continuar', exact: true }).click();
            await page.getByRole('heading', { name: 'Escolha a cor', exact: true }).waitFor();
            const grupo = page.getByRole('radiogroup', { name: 'Cor', exact: true });
            assert.equal(await grupo.getByRole('radio').count(), 31);
            for (const nome of ['Loiro Ombreado', 'Morena Iluminada', 'Loiro Mel', 'Chocolate']) {
                const opcao = grupo.getByRole('radio', { name: nome, exact: true });
                await opcao.click();
                await opcao.and(page.locator('[aria-checked="true"]')).waitFor();
                assert.equal(await opcao.getAttribute('aria-checked'), 'true');
            }
            const familias = page.getByRole('group', { name: 'Família de cores', exact: true });
            await familias.getByRole('button', { name: 'Iluminados', exact: true }).click();
            await grupo.getByRole('radio', { name: 'Chocolate', exact: true }).waitFor({ state: 'hidden' });
            assert(await grupo.getByRole('radio', { name: 'Morena Iluminada Mel', exact: true }).isVisible());
            assert.equal(await grupo.getByRole('radio', { name: 'Chocolate', exact: true }).count(), 0);
            await grupo.getByRole('radio', { name: 'Morena Iluminada Chocolate', exact: true }).click();
            await grupo.getByRole('radio', { name: 'Morena Iluminada Chocolate', exact: true })
                .and(page.locator('[aria-checked="true"]')).waitFor();
            await familias.getByRole('button', { name: 'Todas', exact: true }).click();
            assert.equal(await grupo.getByRole('radio', { name: 'Morena Iluminada Chocolate', exact: true })
                .getAttribute('aria-checked'), 'true');
            const transbordou = await grupo.evaluate(elemento => elemento.scrollWidth > elemento.clientWidth + 1);
            assert.equal(transbordou, false, 'A grade de cores transbordou em ' + width + 'px');
        }
        console.log('31 cores, filtros, seleção e grade aprovados em celular, tablet e desktop. Nenhuma geração de IA foi solicitada.');
    } finally {
        await browser.close();
    }
})().catch(error => { console.error(error); process.exitCode = 1; });
