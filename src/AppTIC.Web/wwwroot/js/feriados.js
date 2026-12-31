// Gestão dos feriados: lista do ano, criar/editar/apagar, importar um ano e recalcular os calendários abrangidos.
// Sem podeEditar (utilizadores dos operadores) só mostra a lista.
window.appTic.feriados = function (base, podeEditar) {
    const $ = id => document.getElementById(id);
    const modalFeriado = podeEditar && new bootstrap.Modal($('modalFeriado')), modalImportar = podeEditar && new bootstrap.Modal($('modalImportar'));
    const datasAlteradas = new Set();
    const dataPt = d => d.split('-').reverse().join('/');
    let lista = [], propostas = [], emEdicao = 0;

    function el(tag, props, ...filhos) { const e = Object.assign(document.createElement(tag), props); e.append(...filhos); return e; }
    function erro(id, mensagem) { $(id).textContent = mensagem || ''; $(id).classList.toggle('d-none', !mensagem); }
    async function obter(url) {
        const r = await fetch(url);
        if (!r.ok) throw new Error(await r.text() || r.statusText);
        return r.json();
    }

    async function carregar() {
        const ano = $('ano').value;
        try {
            const r = await obter(`${base}/Dados?ano=${ano}`);
            if (ano !== $('ano').value) return;
            lista = r;
            desenhar();
        } catch (e) { appTic.avisar(e.message, 'Erro'); }
    }

    function desenhar() {
        const filtro = $('filtro').value;
        const linhas = lista.filter(f => !filtro || (f.Tipo === 'Municipal') === (filtro === 'municipal')).map(f => {
            const editar = el('button', { type: 'button', className: 'btn btn-sm btn-outline-primary', title: 'Editar' }, el('i', { className: 'bi bi-pencil' }));
            const apagar = el('button', { type: 'button', className: 'btn btn-sm btn-outline-danger ms-1', title: 'Eliminar' }, el('i', { className: 'bi bi-trash' }));
            editar.addEventListener('click', () => abrir(f));
            apagar.addEventListener('click', async () => {
                if (!await appTic.confirmar(`Eliminar o feriado ${f.Municipio ?? f.Descricao} de ${dataPt(f.Data)}?`)) return;
                try { await depois((await appTic.postJson(`${base}/Apagar/${f.Id}`, {})).Datas); } catch (e) { appTic.avisar(e.message, 'Erro'); }
            });
            const cor = f.Tipo === 'Municipal' ? 'text-bg-info' : f.Tipo === 'Nacional' ? 'text-bg-primary' : 'text-bg-secondary';
            return el('tr', {}, el('td', {}, dataPt(f.Data)), el('td', {}, f.DiaSemana), el('td', {}, f.Descricao),
                el('td', {}, el('span', { className: 'badge ' + cor }, f.Tipo)), el('td', {}, f.Municipio ?? ''), el('td', { className: 'text-end text-nowrap' }, ...(podeEditar ? [editar, apagar] : [])));
        });
        $('feriados').replaceChildren(...(linhas.length ? linhas : [el('tr', {}, el('td', { colSpan: 6, className: 'text-muted' }, 'Sem feriados.'))]));
        const falta = [['nacionais', f => f.Tipo !== 'Municipal'], ['municipais', f => f.Tipo === 'Municipal']].filter(([, t]) => !lista.some(t)).map(([n]) => n);
        erro('aviso', falta.length ? `Não há feriados ${falta.join(' nem ')} em ${$('ano').value}. ${podeEditar ? 'Use "Importar ano…".' : 'São importados pelo Admin.'}` : '');
    }

    function abrir(f) {
        emEdicao = f?.Id ?? 0;
        $('tituloFeriado').textContent = f ? 'Editar feriado' : 'Novo feriado';
        $('tipo').value = f?.TipoId ?? '';
        $('data').value = f?.Data ?? '';
        $('descricao').value = f?.Descricao ?? '';
        erro('erroFeriado');
        modalFeriado.show();
    }

    // Depois de gravar: atualiza a lista e mostra os calendários que incluem as datas alteradas.
    async function depois(datas) {
        datas.forEach(d => datasAlteradas.add(d));
        await carregar();
        const calendarios = await appTic.postJson(`${base}/Abrangidos`, [...datasAlteradas]);
        $('listaCalendarios').replaceChildren(...calendarios.map(c => el('div', { className: 'form-check' },
            el('input', { type: 'checkbox', className: 'form-check-input', id: 'cal' + c.Id, value: c.Id, checked: true }),
            el('label', { className: 'form-check-label', htmlFor: 'cal' + c.Id }, `${c.Descricao} (${c.Periodo}; ${c.Circulacoes} circulação(ões))`))));
        $('painelCalendarios').classList.toggle('d-none', calendarios.length === 0);
    }

    $('ano').addEventListener('change', carregar);
    $('filtro').addEventListener('change', desenhar);
    if (!podeEditar) { carregar(); return; }
    $('novo').addEventListener('click', () => abrir(null));
    $('formFeriado').addEventListener('submit', async e => {
        e.preventDefault();
        try {
            const r = await appTic.postJson(`${base}/Guardar`, { Id: emEdicao, TipoId: Number($('tipo').value), Data: $('data').value || null, Descricao: $('descricao').value });
            modalFeriado.hide();
            mostrarAno($('data').value.slice(0, 4));
            await depois(r.Datas);
        } catch (x) { erro('erroFeriado', x.message); }
    });

    function mostrarAno(ano) {
        if (![...$('ano').options].some(o => o.value === ano)) $('ano').add(new Option(ano, ano));
        $('ano').value = ano;
    }

    // ---- Importar ----
    const escolhidas = () => [...$('propostas').querySelectorAll('input:checked')].map(c => propostas[c.value]);
    const contar = () => { $('importar').disabled = escolhidas().length === 0; };
    function limparPropostas() { propostas = []; $('propostas').replaceChildren(); $('todas').checked = false; erro('erroImportar'); contar(); }

    $('abrirImportar').addEventListener('click', () => { $('anoImportar').value = $('ano').value; limparPropostas(); modalImportar.show(); });
    ['anoImportar', 'nacionais', 'fonte'].forEach(id => $(id).addEventListener('change', limparPropostas));
    $('prever').addEventListener('click', async () => {
        limparPropostas();
        $('prever').disabled = true;
        try {
            propostas = await obter(`${base}/Prever?` + new URLSearchParams({ ano: $('anoImportar').value, nacionais: $('nacionais').checked, fonte: $('fonte').value }));
            $('propostas').replaceChildren(...propostas.map((p, i) => el('tr', { className: p.Estado === 'Já existe' ? 'text-muted' : '' },
                el('td', {}, el('input', { type: 'checkbox', className: 'form-check-input', value: i, checked: p.Estado === 'Novo', disabled: p.Estado === 'Já existe', ariaLabel: p.Descricao })),
                el('td', {}, dataPt(p.Data)), el('td', {}, p.Descricao), el('td', {}, p.Municipio ?? ''), el('td', {}, p.Fonte),
                el('td', { className: p.Estado === 'Outra data' ? 'text-danger' : '' }, p.Observacao ? `${p.Estado}: ${p.Observacao}` : p.Estado))));
            contar();
        } catch (e) { erro('erroImportar', e.message); }
        $('prever').disabled = false;
    });
    $('propostas').addEventListener('change', contar);
    $('todas').addEventListener('change', e => { $('propostas').querySelectorAll('input:not(:disabled)').forEach(c => { c.checked = e.target.checked; }); contar(); });
    $('importar').addEventListener('click', async () => {
        const itens = escolhidas().map(({ TipoId, Data, Descricao }) => ({ TipoId, Data, Descricao }));
        $('importar').disabled = true;
        try {
            const r = await appTic.postJson(`${base}/Importar`, itens);
            modalImportar.hide();
            mostrarAno($('anoImportar').value);
            await depois(r.Datas);
        } catch (e) { erro('erroImportar', e.message); contar(); }
    });

    // ---- Recalcular ----
    $('fecharCalendarios').addEventListener('click', () => $('painelCalendarios').classList.add('d-none'));
    $('recalcular').addEventListener('click', async () => {
        const ids = [...$('listaCalendarios').querySelectorAll('input:checked')].map(c => Number(c.value));
        if (!ids.length) return;
        $('recalcular').disabled = true;
        try {
            const r = await appTic.postJson(`${base}/Recalcular`, ids);
            datasAlteradas.clear();
            $('painelCalendarios').classList.add('d-none');
            appTic.avisar(`${r.Total} calendário(s) recalculado(s).`);
        } catch (e) { appTic.avisar(e.message, 'Erro'); }
        $('recalcular').disabled = false;
    });

    carregar();
};
