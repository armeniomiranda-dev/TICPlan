// Indicadores de um plano de operação (PlanosOperacao/Details) ou do plano geral de um ano (PlanosOperacao/Index, data-geral).
(function () {
    document.querySelectorAll('.plano-indicadores').forEach(raiz => {
        // Dentro de um painel fechado, só se calcula na primeira abertura (o gráfico precisa da largura final).
        const painel = raiz.closest('.collapse:not(.show)');
        if (painel) painel.addEventListener('shown.bs.collapse', () => desenhar(raiz), { once: true });
        else desenhar(raiz);
    });

async function desenhar(raiz) {
    const geral = 'geral' in raiz.dataset;
    const idMeses = `indMeses${raiz.dataset.ano}`;
    const COR = '#007A5A', NEUTRA = '#a9b0b6';
    const TIPOS = [ // as mesmas cores da página inicial
        { k: 'Origem', rotulo: 'Iniciam no TIC', cor: '#198754' },
        { k: 'Destino', rotulo: 'Terminam no TIC', cor: '#6f42c1' },
        { k: 'Passagem', rotulo: 'De passagem', cor: '#6c757d' }];
    const DIAS = ['Seg', 'Ter', 'Qua', 'Qui', 'Sex', 'Sáb', 'Dom'];
    const MESES = ['Jan', 'Fev', 'Mar', 'Abr', 'Mai', 'Jun', 'Jul', 'Ago', 'Set', 'Out', 'Nov', 'Dez'];

    const esc = s => String(s).replace(/[&<>"']/g, c => `&#${c.charCodeAt(0)};`);
    const num = (n, casas = 0) => n.toLocaleString('pt-PT', { maximumFractionDigits: casas, useGrouping: 'always' });
    const pct = (n, total) => total > 0 ? (n > 0 && n * 100 / total < 1 ? '<1%' : `${Math.round(n * 100 / total)}%`) : '–';
    const data = d => d.split('-').reverse().join('/');
    const dataSemana = d => `${DIAS[(new Date(d + 'T00:00').getDay() + 6) % 7].toLowerCase()}, ${data(d)}`;

    const mosaico = (icone, titulo, valor, detalhe, ajuda) => `
        <div class="col-6 col-md-4 col-xl"><div class="card h-100" title="${esc(ajuda)}"><div class="card-body py-2">
            <div class="text-muted small"><i class="bi bi-${icone}" aria-hidden="true"></i> ${titulo}</div>
            <div class="ind-valor">${valor}</div><div class="small text-muted">${detalhe}</div>
        </div></div></div>`;
    const cartao = (classe, titulo, sub, corpo) => `
        <div class="${classe}"><div class="card h-100"><div class="card-body">
            <h3 class="h6 mb-1">${titulo}</h3><div class="text-muted small mb-3">${sub}</div>${corpo}
        </div></div></div>`;
    const linhaBarra = (nome, n, max, total, cor, titulo, forte) => `
        <div class="ind-linha small" title="${esc(titulo)}">
            <span class="text-truncate${forte ? ' fw-bold' : ''}">${esc(nome)}</span>
            <div><div class="ind-barra" style="width:${n * 100 / max}%;background:${cor}"></div></div>
            <span class="text-end fw-semibold">${pct(n, total)}</span><span class="text-end text-muted">${num(n)}</span>
        </div>`;

    function mosaicos(r) {
        const o = r.Operacao, m = o.Medias, pico = o.Pico, perm = o.Permanencia;
        const total = r.Terminal.reduce((s, t) => s + t.Viagens, 0);
        const lugar = r.Terminal.findIndex(t => t.DoPlano);
        const lista = [
            mosaico('bus-front', 'Viagens no ano', num(o.Viagens),
                `${num(o.DiasComOperacao)} dias, ${data(o.PrimeiroDia)} a ${data(o.UltimoDia)}${o.DiasSemOperacao ? `; ${num(o.DiasSemOperacao)} sem viagens pelo meio` : ''}`,
                'Cada dia em que uma circulação se realiza conta uma viagem.'),
            mosaico('calendar-week', 'Média por dia útil', num(m.Uteis, 1), `sábados ${num(m.Sabados, 1)} · domingos e feriados ${num(m.DomingosFeriados, 1)}`,
                'Entre o primeiro e o último dia com operação. Contam os feriados nacionais.'),
            mosaico('graph-up-arrow', 'Dia mais carregado', num(o.ViagensDiaPico), `viagens · ${dataSemana(o.DiaPico)}`, 'O primeiro dia do ano com o maior número de viagens.'),
            pico ? mosaico('stoplights', 'Pico no terminal', num(pico.Veiculos),
                `veículos · ${data(pico.Dia)} às ${pico.Hora}` + (pico.VeiculosTerminal != null ? (pico.VeiculosTerminal === pico.Veiculos ? `<br>o terminal tem ${num(r.CaisOperacionais)} cais` : `<br>${geral ? 'com as circulações sem plano' : 'todos os operadores'}: ${num(pico.VeiculosTerminal)} para ${num(r.CaisOperacionais)} cais`) : ''),
                'Veículos presentes no mesmo quarto de hora, no primeiro momento em que se atinge o máximo. Podem suceder-se no mesmo cais.') : '',
            perm ? mosaico('hourglass-split', 'Permanência mediana', `${num(perm.Mediana)} min`,
                `${pct(perm.Longas, perm.Total)} acima de 30 min · ${pct(perm.ComEstimativa, perm.Total)} com hora estimada`,
                'Tempo entre a chegada e a partida. Nas viagens que iniciam ou terminam no TIC conta o tempo de embarque/desembarque.') : '',
            lugar >= 0 && r.Terminal.length > 1 ? mosaico('pie-chart', 'Peso no terminal', pct(o.Viagens, total), `das viagens do ano · ${lugar + 1}.º de ${r.Terminal.length}`,
                'Viagens deste plano no total dos planos em vigor e das circulações sem plano do mesmo ano.') : ''];
        return `<div class="row g-3 mb-3">${lista.join('')}</div>`;
    }

    function calor(o) {
        const max = Math.max(...o.SemanaHora.flat());
        if (max === 0) return '<div class="text-muted small">Sem horas no TIC.</div>';
        const celula = (v, d, h) => {
            const f = v / max;
            const estilo = v > 0 ? `background:color-mix(in srgb, ${COR} ${Math.round(8 + 92 * f)}%, #fff);color:${f > .55 ? '#fff' : '#212529'}` : 'background:#f4f5f6';
            return `<td style="${estilo}" title="${DIAS[d]}, ${h}h–${h + 1}h: ${num(v, 2)} viagens por dia, em média">${v === 0 ? '' : v < 1 ? '<1' : num(v)}</td>`;
        };
        return `<div class="table-responsive"><table class="ind-calor"><thead><tr><th scope="col" style="width:3.5rem"></th>${[...Array(24).keys()].map(h => `<th scope="col">${h}h</th>`).join('')}</tr></thead>
            <tbody>${o.SemanaHora.map((l, d) => `<tr><th scope="row">${DIAS[d]}</th>${l.map((v, h) => celula(v, d, h)).join('')}</tr>`).join('')}</tbody></table></div>`;
    }

    function tipos(o) {
        const total = TIPOS.reduce((s, t) => s + o[t.k], 0);
        if (total === 0) return '<div class="text-muted small">Sem horas no TIC.</div>';
        return TIPOS.map(t => linhaBarra(t.rotulo, o[t.k], Math.max(...TIPOS.map(x => o[x.k])), total, t.cor, `${t.rotulo}: ${num(o[t.k])} viagens`)).join('')
            + (o.SemHoras ? `<div class="form-text">${num(o.SemHoras)} viagens sem horas no TIC não entram.</div>` : '');
    }

    function quotas(r) {
        const total = r.Terminal.reduce((s, t) => s + t.Viagens, 0), max = r.Terminal[0].Viagens;
        const vistos = r.Terminal.filter((t, i) => i < 8 || t.DoPlano), outros = r.Terminal.filter(t => !vistos.includes(t));
        const nOutros = outros.reduce((s, t) => s + t.Viagens, 0);
        return vistos.map(t => linhaBarra(t.Nome, t.Viagens, max, total, geral || t.DoPlano ? COR : NEUTRA,
            `${t.Nome}${t.Grupo ? ' (grupo)' : ''}: ${num(t.Viagens)} viagens`, t.DoPlano)).join('')
            + (outros.length ? `<div class="form-text">Mais ${outros.length} com ${num(nOutros)} viagens (${pct(nOutros, total)}).</div>` : '');
    }

    // Variação em texto neutro: mais viagens não é bom nem mau por si.
    function variacao(antes, depois, emPercentagem = true) {
        if (antes == null || depois == null) return '–';
        const dif = depois - antes;
        if (Math.abs(dif) < .05) return '=';
        const sinal = dif > 0 ? '+' : '−';
        if (!emPercentagem) return sinal + num(Math.abs(dif), 1);
        return antes > 0 ? `${sinal}${num(Math.abs(dif) * 100 / antes, 1)}%` : 'novo';
    }

    function comparacao(c) {
        const a = c.Anterior, b = c.Atual;
        const v = n => n == null ? '–' : num(n, 1);
        const linha = (nome, x, y, p = true, un = '') => `<tr><th scope="row" class="fw-normal">${nome}</th><td class="text-end text-muted">${v(x)}${un}</td>
            <td class="text-end">${v(y)}${un}</td><td class="text-end fw-semibold">${variacao(x, y, p)}</td></tr>`;
        const tabela = (primeira, linhas) => `<table class="table table-sm small mb-0"><thead><tr><th scope="col">${primeira}</th><th scope="col" class="text-end">${a.Ano}</th>
            <th scope="col" class="text-end">${b.Ano}</th><th scope="col" class="text-end">Variação</th></tr></thead><tbody>${linhas}</tbody></table>`;
        return `<div class="row g-4"><div class="col-lg-6">${tabela('Indicador',
                linha('Viagens', a.Viagens, b.Viagens)
                + linha('Média por dia útil', a.Medias.Uteis, b.Medias.Uteis)
                + linha('Média por sábado', a.Medias.Sabados, b.Medias.Sabados)
                + linha('Média por domingo ou feriado', a.Medias.DomingosFeriados, b.Medias.DomingosFeriados)
                + linha('Viagens no dia mais carregado', a.ViagensDiaPico, b.ViagensDiaPico)
                + linha('Pico de veículos no terminal', a.VeiculosPico, b.VeiculosPico, false)
                + linha('Permanência mediana', a.PermanenciaMediana, b.PermanenciaMediana, false, ' min'))}
                <div class="form-text">Circulações, pelo ID de viagem: <strong>${num(c.Novas)}</strong> novas e <strong>${num(c.Retiradas)}</strong> que deixaram de existir.</div></div>
            <div class="col-lg-6">${tabela('Viagens por mês', MESES.map((m, i) => a.Meses[i] == null ? '' : linha(m, a.Meses[i], b.Meses[i])).join(''))}</div></div>`;
    }

    const foraDaComparacao = (nomes, ano) => nomes.length ? `<br>Fora da comparação, por só terem plano em ${ano}: ${esc(nomes.join(', '))}` : '';

    function cartaoComparacao(c) {
        const anterior = raiz.dataset.ano - 1;
        if (!c) return `<div class="col-12"><div class="text-muted small"><i class="bi bi-arrow-left-right" aria-hidden="true"></i> Sem comparação com ${anterior}: ${geral ? 'nenhum grupo ou operador tem plano em vigor nos dois anos, com dias nas mesmas datas' : 'não há plano em vigor deste titular com dias nas mesmas datas'}.</div></div>`;
        return cartao('col-12', `Comparação com ${anterior}`,
            `${geral ? 'Planos em vigor dos dois anos' : `Plano <a href="${esc(raiz.dataset.plano)}/${c.PlanoId}">${esc(c.Codigo)}</a>`}. Só conta o período em comum: ${data(c.De).slice(0, 5)} a ${data(c.Ate).slice(0, 5)} de cada ano`
            + foraDaComparacao(c.SoAtual, raiz.dataset.ano) + foraDaComparacao(c.SoAnterior, anterior), comparacao(c));
    }

    function nomeVerificacao(v) {
        if (!v.Problema) return esc(v.Nome);
        const url = `${raiz.dataset.circulacoes}&problema=${encodeURIComponent(v.Problema)}`;
        return `<a href="${esc(url)}" title="Ver as circulações em causa">${esc(v.Nome)}</a>`;
    }

    function verificacoes(r) {
        const falhas = r.Verificacoes.filter(v => v.Quantos > 0), ok = r.Verificacoes.filter(v => v.Quantos === 0);
        return (falhas.length ? `<ul class="list-unstyled small mb-2">${falhas.map(v => `
                <li class="d-flex gap-2 mb-2"><i class="bi ${v.Grave ? 'bi-x-octagon-fill text-danger' : 'bi-exclamation-triangle-fill text-warning'}" role="img" aria-label="${v.Grave ? 'Grave' : 'Aviso'}"></i>
                    <span class="flex-grow-1">${nomeVerificacao(v)}<br><span class="text-muted">${esc(v.Ajuda)}</span></span>
                    <span class="text-end text-nowrap"><strong>${num(v.Quantos)}</strong> <span class="text-muted">de ${num(v.Total)}</span></span></li>`).join('')}</ul>` : '')
            + (ok.length ? `<div class="small text-muted"><i class="bi bi-check-circle-fill text-success" aria-hidden="true"></i> Sem ocorrências: ${ok.map(v => esc(v.Nome.toLowerCase().replace(/\btic\b/g, 'TIC').replace(/\bid\b/g, 'ID'))).join(', ')}.</div>` : '');
    }

    function graficoMeses(o) {
        ej.charts.Chart.Inject(ej.charts.ColumnSeries, ej.charts.Category, ej.charts.Tooltip);
        const letra = { fontFamily: 'Figtree, sans-serif', size: '12px' };
        new ej.charts.Chart({
            primaryXAxis: { valueType: 'Category', labelStyle: letra, majorGridLines: { width: 0 }, majorTickLines: { width: 0 } },
            primaryYAxis: { minimum: 0, labelStyle: letra, lineStyle: { width: 0 }, majorTickLines: { width: 0 }, majorGridLines: { color: '#e9ecef' } },
            axisLabelRender: a => { if (a.axis.name === 'primaryYAxis') a.text = Number.isInteger(a.value) ? num(a.value) : ''; },
            chartArea: { border: { width: 0 } },
            series: [{ type: 'Column', xName: 'Mes', yName: 'Viagens', fill: COR, columnWidth: .6, cornerRadius: { topLeft: 4, topRight: 4 },
                       dataSource: o.Meses.map((n, i) => ({ Mes: MESES[i], Viagens: n })) }],
            tooltip: { enable: true },
            tooltipRender: a => { a.text = `${MESES[a.point.index]} ${raiz.dataset.ano}: <b>${num(o.Meses[a.point.index])}</b> viagens`; },
            legendSettings: { visible: false }, height: '240px'
        }, `#${idMeses}`);
    }

    try {
        const resposta = await fetch(raiz.dataset.url);
        if (!resposta.ok) throw new Error(resposta.status);
        const r = await resposta.json(), o = r.Operacao;
        const qualidade = cartao('col-lg-6', 'A tratar', `Dados em falta e prazos das circulações ${geral ? 'dos planos em vigor' : 'do plano'}`, verificacoes(r));
        if (o.Viagens === 0) {
            raiz.innerHTML = `<div class="alert alert-info small">${geral ? 'Os planos em vigor não têm' : 'O plano não tem'} dias de operação em ${raiz.dataset.ano}: ainda não há viagens para medir.</div><div class="row g-3">${qualidade}</div>`;
            return;
        }
        const maxDestino = r.Destinos[0]?.Viagens;
        raiz.innerHTML = mosaicos(r) + '<div class="row g-3">'
            + cartao('col-12', 'Viagens por hora e dia da semana', 'Média por dia, à hora de chegada ao TIC (ou de partida, se a viagem inicia no TIC). Mais escuro = mais viagens', calor(o))
            + cartao('col-lg-6', 'Viagens por mês', 'Sazonalidade ao longo do ano', `<div id="${idMeses}" style="height:240px"></div>`)
            + cartao('col-lg-6', 'Tipo de viagem', 'Quem inicia ou termina no TIC ocupa o cais de forma diferente de quem está de passagem', tipos(o))
            + cartao('col-lg-6', 'Destinos principais', `Percentagem das ${num(r.PartemDoTic)} viagens que partem do TIC`,
                r.Destinos.map(d => linhaBarra(d.Nome, d.Viagens, maxDestino, r.PartemDoTic, COR, `${[d.Nome, ...d.OutrosNomes].join(' · ')}: ${num(d.Viagens)} viagens`)).join('')
                || '<div class="text-muted small">Nenhuma viagem com destino indicado parte do TIC.</div>')
            + (r.Terminal.length > 1 ? cartao('col-lg-6', `Viagens no terminal em ${raiz.dataset.ano}`, `Por grupo, ou por operador quando não tem grupo${geral ? '' : '; a verde, o titular deste plano'}`, quotas(r)) : '')
            + qualidade + cartaoComparacao(r.Comparacao) + '</div>';
        graficoMeses(o);
    } catch (e) {
        console.error(e);
        raiz.innerHTML = '<div class="alert alert-warning small">Não foi possível calcular os indicadores. Recarregue a página para tentar de novo.</div>';
    }
}
})();
