// Visão geral do plano de operação na página inicial: o ano escolhido face aos dois anteriores, no máximo.
// Os indicadores completos estão em PlanosOperacao (plano-indicadores.js).
(function () {
    const raiz = document.getElementById('planoResumo');
    if (!raiz) return;
    const corpo = raiz.querySelector('[data-corpo]'), sub = raiz.querySelector('[data-sub]');
    const anos = raiz.querySelector('[data-anos]'), ligacao = raiz.querySelector('[data-ligacao]');
    const MESES = ['Jan', 'Fev', 'Mar', 'Abr', 'Mai', 'Jun', 'Jul', 'Ago', 'Set', 'Out', 'Nov', 'Dez'];
    // O ano em foco a verde; os anteriores a cinzento, distinguidos também pelo traço (0, 1 ou 2 anos antes).
    const ESTILOS = [{ cor: '#007A5A', largura: 3, traco: '' }, { cor: '#6c757d', largura: 2, traco: '' }, { cor: '#8d959c', largura: 2, traco: '5,4' }];
    let pedido = 0, grafico = null;

    const esc = s => String(s).replace(/[&<>"']/g, c => `&#${c.charCodeAt(0)};`);
    const num = (n, casas = 0) => n.toLocaleString('pt-PT', { maximumFractionDigits: casas, useGrouping: 'always' });
    const data = d => d.split('-').reverse().join('/');

    // Texto neutro: mais viagens não é bom nem mau por si.
    function variacao(antes, depois, absoluta) {
        if (antes == null || depois == null) return '–';
        const dif = depois - antes, sinal = dif > 0 ? '+' : '−';
        if (Math.abs(dif) < .05) return '=';
        if (absoluta) return sinal + num(Math.abs(dif), 1);
        return antes > 0 ? `${sinal}${num(Math.abs(dif) * 100 / antes, 1)}%` : 'novo';
    }

    function mosaico(r, titulo, valor, detalhe, campo, absoluta) {
        const linhas = r.Comparacoes.map(c => {
            const a = campo(c.Anterior), b = campo(c.Atual);
            const ajuda = a == null || b == null ? 'Sem dados para comparar' : `No período e operadores em comum: ${num(a, 1)} em ${c.Ano}, ${num(b, 1)} em ${r.Ano}`;
            return `<div class="d-flex justify-content-between gap-2 small" title="${esc(ajuda)}"><span class="text-muted">face a ${c.Ano}</span><span class="fw-semibold">${variacao(a, b, absoluta)}</span></div>`;
        }).join('');
        return `<div class="col-6"><div class="border rounded p-2 h-100">
            <div class="text-muted small">${titulo}</div><div class="ind-valor">${valor}</div>
            <div class="small text-muted mb-1">${detalhe}</div>${linhas}</div></div>`;
    }

    function nota(r) {
        const semComparacao = r.Evolucao.slice(1).map(e => e.Ano).filter(a => !r.Comparacoes.some(c => c.Ano === a));
        const fora = (nomes, ano) => nomes.length ? ` Só com plano em ${ano}: ${esc(nomes.join(', '))}.` : '';
        const linhas = r.Comparacoes.map(c => `<div><strong>Face a ${c.Ano}:</strong> de ${data(c.De).slice(0, 5)} a ${data(c.Ate).slice(0, 5)}.${fora(c.SoAtual, r.Ano)}${fora(c.SoAnterior, c.Ano)}</div>`);
        if (linhas.length) linhas.unshift('<div>As variações contam só os operadores ou grupos com plano nos dois anos e as mesmas datas; os totais e o gráfico contam o plano todo.</div>');
        if (semComparacao.length) linhas.push(`<div>Sem variação face a ${semComparacao.join(' e ')}: não há operadores com plano nos dois anos e dias nas mesmas datas.</div>`);
        if (r.Evolucao.length === 1) linhas.push(`<div>Sem planos em vigor em ${r.Ano - 1} nem em ${r.Ano - 2} para comparar.</div>`);
        return `<div class="form-text mt-3">${linhas.join('')}</div>`;
    }

    function tabela(r) {
        return `<details class="small mt-2"><summary>Ver os valores por mês</summary><div class="table-responsive"><table class="table table-sm small mb-0 mt-2">
            <thead><tr><th scope="col">Ano</th>${MESES.map(m => `<th scope="col" class="text-end">${m}</th>`).join('')}<th scope="col" class="text-end">Total</th></tr></thead>
            <tbody>${r.Evolucao.map(e => `<tr><th scope="row">${e.Ano}</th>${e.Meses.map(n => `<td class="text-end">${n == null ? '–' : num(n)}</td>`).join('')}<td class="text-end fw-semibold">${num(e.Viagens)}</td></tr>`).join('')}</tbody></table></div></details>`;
    }

    function desenharGrafico(r) {
        ej.charts.Chart.Inject(ej.charts.LineSeries, ej.charts.Category, ej.charts.Tooltip, ej.charts.Legend, ej.charts.Crosshair);
        const letra = { fontFamily: 'Figtree, sans-serif', size: '12px' };
        // Do mais antigo para o mais recente: o ano em foco fica por cima.
        const series = [...r.Evolucao].reverse().map(e => {
            const s = ESTILOS[r.Ano - e.Ano];
            return { type: 'Line', name: String(e.Ano), xName: 'Mes', yName: 'Viagens', fill: s.cor, width: s.largura, dashArray: s.traco,
                marker: { visible: true, width: 8, height: 8, shape: 'Circle', isFilled: true }, emptyPointSettings: { mode: 'Gap' }, dataSource: e.Meses.map((n, i) => ({ Mes: MESES[i], Viagens: n })) };
        });
        grafico = new ej.charts.Chart({
            primaryXAxis: { valueType: 'Category', labelStyle: letra, majorGridLines: { width: 0 }, majorTickLines: { width: 0 }, crosshairTooltip: { enable: false } },
            primaryYAxis: { minimum: 0, labelStyle: letra, lineStyle: { width: 0 }, majorTickLines: { width: 0 }, majorGridLines: { color: '#e9ecef' } },
            axisLabelRender: a => { if (a.axis.name === 'primaryYAxis') a.text = Number.isInteger(a.value) ? num(a.value) : ''; },
            chartArea: { border: { width: 0 } }, series,
            crosshair: { enable: true, lineType: 'Vertical', line: { width: 1, color: '#ced4da' } },
            tooltip: { enable: true, shared: true, textStyle: letra, header: 'Viagens em ${point.x}', format: '${series.name}: <b>${point.y}</b>' },
            sharedTooltipRender: a => { a.text = a.data.map(d => `${d.seriesName}: <b>${num(d.pointY)}</b>`); },
            legendSettings: { visible: series.length > 1, position: 'Top', alignment: 'Near', textStyle: letra, toggleVisibility: false }, height: '270px'
        }, '#planoResumoGrafico');
    }

    function desenhar(r) {
        const o = r.Operacao, m = o.Medias, pico = o.Pico;
        sub.textContent = `(plano geral de ${r.Ano}: ${num(r.Planos)} ${r.Planos === 1 ? 'plano' : 'planos'} em vigor)`;
        ligacao.href = `${raiz.dataset.detalhe}?ano=${r.Ano}`;
        anos.innerHTML = r.Anos.map(a => `<option value="${a}"${a === r.Ano ? ' selected' : ''}>${a}</option>`).join('');
        anos.hidden = r.Anos.length < 2;
        grafico?.destroy();
        grafico = null;
        if (o.Viagens === 0) {
            corpo.innerHTML = `<div class="text-muted small">Os planos em vigor não têm dias de operação em ${r.Ano}.</div>`;
            return;
        }
        corpo.innerHTML = `<div class="row g-3"><div class="col-lg-5"><div class="row g-2">`
            + mosaico(r, 'Viagens no ano', num(o.Viagens), `${data(o.PrimeiroDia)} a ${data(o.UltimoDia)}`, a => a.Viagens)
            + mosaico(r, 'Média por dia útil', num(m.Uteis, 1), `sáb. ${num(m.Sabados, 1)} · dom. e feriados ${num(m.DomingosFeriados, 1)}`, a => a.Medias.Uteis)
            + mosaico(r, 'Dia mais carregado', num(o.ViagensDiaPico), `viagens · ${data(o.DiaPico)}`, a => a.ViagensDiaPico)
            + mosaico(r, 'Pico no terminal', pico ? num(pico.Veiculos) : '–', pico ? `veículos · ${data(pico.Dia)} às ${pico.Hora} · ${num(r.CaisOperacionais)} cais` : 'sem horas no TIC', a => a.VeiculosPico, true)
            + `</div></div><div class="col-lg-7"><div class="small fw-semibold">Viagens por mês</div><div id="planoResumoGrafico" style="height:270px"></div>${tabela(r)}</div></div>${nota(r)}`;
        desenharGrafico(r);
    }

    async function carregar(ano) {
        const este = ++pedido;
        try {
            const resposta = await fetch(raiz.dataset.url + (ano ? `?ano=${ano}` : ''));
            if (!resposta.ok) throw new Error(resposta.status);
            const r = resposta.status === 204 ? null : await resposta.json();
            if (este !== pedido) return; // entretanto escolheu-se outro ano
            if (r) desenhar(r);
            else corpo.innerHTML = '<div class="text-muted small">Ainda não há planos de operação em vigor.</div>';
        } catch (e) {
            if (este !== pedido) return;
            console.error(e);
            corpo.innerHTML = '<div class="alert alert-warning small mb-0">Não foi possível calcular a visão geral. Recarregue a página para tentar de novo.</div>';
        } finally {
            if (este === pedido) corpo.style.opacity = '';
        }
    }

    anos.addEventListener('change', () => { corpo.style.opacity = .5; carregar(anos.value); });
    carregar();
})();
