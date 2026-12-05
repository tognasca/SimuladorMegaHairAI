(function () {
    'use strict';

    var status = document.getElementById('status');
    var codigo = document.getElementById('codigo');
    var fotos = document.getElementById('fotos');
    var orcamento = document.getElementById('orcamento');
    var chave;
    var revisao = '';
    var timeout;

    function foto(quadro, imagem, url) {
        var wrapper = document.getElementById(quadro);
        var img = document.getElementById(imagem);
        wrapper.hidden = !url;
        if (url && img.getAttribute('src') !== url) img.setAttribute('src', url);
        if (!url) img.removeAttribute('src');
    }

    function mostrarEscolhas(tela) {
        var painel = document.getElementById('escolhas'), grupos = document.getElementById('grupos'), ref = document.getElementById('referencia');
        painel.hidden = true; grupos.textContent = ''; ref.hidden = true; ref.removeAttribute('src');
        if (!tela.escolhas) return;
        var dados; try { dados = JSON.parse(tela.escolhas); } catch (_) { return; }
        painel.hidden = false; document.getElementById('titulo-escolhas').textContent = dados.titulo;
        if (dados.referencia) { ref.src = dados.referencia; ref.hidden = false; }
        dados.grupos.forEach(function(g) {
            var bloco = document.createElement('section'); bloco.className = 'grupo';
            var titulo = document.createElement('h3'); titulo.textContent = g.titulo; bloco.appendChild(titulo);
            var lista = document.createElement('div'); lista.className = 'opcoes';
            g.opcoes.forEach(function(o) {
                var item = document.createElement('span'); item.className = 'opcao' + (o.selecionada ? ' sel' : '');
                if (o.cor) { var amostra = document.createElement('span'); amostra.className = 'amostra'; amostra.style.backgroundColor = o.cor; item.appendChild(amostra); }
                item.appendChild(document.createTextNode(o.nome)); lista.appendChild(item);
            }); bloco.appendChild(lista); grupos.appendChild(bloco);
        });
    }
    var faseAnterior = '';
    var modoRemotoAnterior = null;
    var main = document.querySelector('main');
    var controles = document.getElementById('controles');
    var studio = document.getElementById('studio');
    var loading = document.getElementById('loading');
    controles.addEventListener('click', function(e) {
        var modo = e.target.getAttribute('data-modo');
        if (modo) main.setAttribute('data-modo', modo);
        if (e.target.id === 'fullscreen') {
            var fn = main.requestFullscreen || main.webkitRequestFullscreen;
            if (fn) { try { var p = fn.call(main); if(p && p.catch) p.catch(function(){}); } catch(_){} }
        }
    });
    function exibir(tela) {
        var gerando = tela.fase === 'gerando';
        var resultado = tela.fase === 'resultado' && !!tela.depois;
        if (faseAnterior !== tela.fase) main.setAttribute('data-modo','comparar');
        if (tela.modo !== modoRemotoAnterior && ['comparar','antes','depois','ampliado'].indexOf(tela.modo) >= 0) main.setAttribute('data-modo', tela.modo);
        modoRemotoAnterior = tela.modo;
        faseAnterior = tela.fase;
        loading.hidden = !gerando;
        studio.hidden = gerando;
        controles.hidden = !resultado;
        studio.className = tela.escolhas ? 'com-escolhas' : '';
        document.getElementById('mensagem-loading').textContent = tela.estilo || 'Preparando cada detalhe do seu novo visual…';
        mostrarEscolhas(tela);
        status.textContent = tela.fase === 'aguardando' ? 'Digite o código no tablet do salão.' :
            tela.fase === 'gerando' ? 'Preparando seu novo visual…' :
            tela.fase === 'foto' ? 'Vamos preparar sua fotografia.' : tela.fase === 'privado' ? 'Aguarde um instante.' : tela.estilo || 'Tudo pronto para a próxima transformação.';
        codigo.hidden = tela.fase !== 'aguardando';
        fotos.hidden = gerando || !(tela.antes || tela.depois);
        foto('original', 'antes', tela.antes);
        foto('simulacao', 'depois', tela.depois);
        orcamento.hidden = gerando || !tela.orcamento;
        orcamento.textContent = tela.orcamento || '';
    }

    function consultar() {
        var xhr = new XMLHttpRequest();
        xhr.open('GET', '/salao-tv/tela');
        xhr.setRequestHeader('X-Salao-TV', chave);
        xhr.setRequestHeader('If-None-Match', revisao || '""');
        xhr.timeout = 6000;
        xhr.onloadend = function () {
            if (xhr.status === 404) { iniciar(); return; }
            if (xhr.status === 200) {
                revisao = xhr.getResponseHeader('ETag') || '';
                exibir(JSON.parse(xhr.responseText));
            } else if (xhr.status !== 304) {
                exibir({ fase: 'pronto' });
                status.textContent = 'Reconectando à sessão…';
                revisao = '';
            }
            timeout = setTimeout(consultar, 1200);
        };
        xhr.send();
    }

    function iniciar() {
        clearTimeout(timeout);
        revisao = '';
        exibir({ fase: 'pronto' });
        status.textContent = 'Preparando o pareamento…';
        var xhr = new XMLHttpRequest();
        xhr.open('POST', '/salao-tv/sessao');
        xhr.timeout = 6000;
        xhr.onloadend = function () {
            if (xhr.status !== 200) {
                status.textContent = 'Aguardando conexão…';
                timeout = setTimeout(iniciar, 5000);
                return;
            }
            var sessao = JSON.parse(xhr.responseText);
            chave = sessao.chave;
            codigo.textContent = sessao.codigo;
            exibir({ fase: 'aguardando' });
            consultar();
        };
        xhr.send();
    }

    iniciar();
}());
