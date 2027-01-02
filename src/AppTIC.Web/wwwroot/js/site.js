// Utilitários partilhados MobtTIC.
let modalAberto = Promise.resolve();

function mostrarModal(opcoes) {
    const { mensagem, titulo = 'Confirmar', cancelar = 'Cancelar', ...resto } = typeof opcoes === 'string' ? { mensagem: opcoes } : opcoes;
    const verbo = mensagem.match(/^\p{Lu}\p{Ll}*[aei]r(?=\s)/u)?.[0];
    const botao = resto.botao ?? verbo ?? 'Confirmar';
    const classe = resto.classe ?? (/^(Eliminar|Apagar|Retirar|Desfazer|Desmarcar|Substituir|Repor)$/.test(verbo) ? 'btn-danger' : 'btn-primary');
    const el = document.getElementById('modalConfirmar'), ok = document.getElementById('confirmarOk');
    document.getElementById('confirmarTitulo').textContent = titulo;
    document.getElementById('confirmarMensagem').textContent = mensagem;
    document.getElementById('confirmarCancelar').textContent = cancelar ?? '';
    document.getElementById('confirmarCancelar').classList.toggle('d-none', !cancelar);
    ok.textContent = botao;
    ok.className = `btn ${classe}`;
    const modal = bootstrap.Modal.getOrCreateInstance(el);
    return new Promise(resolve => {
        let resposta = false;
        const aoOk = () => { resposta = true; modal.hide(); };
        ok.disabled = true; // o Bootstrap ignora hide() enquanto o modal está a abrir
        ok.addEventListener('click', aoOk);
        el.addEventListener('shown.bs.modal', () => { ok.disabled = false; ok.focus(); }, { once: true });
        el.addEventListener('hidden.bs.modal', () => { ok.removeEventListener('click', aoOk); resolve(resposta); }, { once: true });
        modal.show();
    });
}

window.appTic = {
    token: () => document.querySelector('meta[name="request-verification-token"]').content,

    // Confirmação no modal #modalConfirmar (_Layout), em vez do confirm() do browser. Resolve true se confirmar.
    // Aceita só a mensagem: o botão fica com o verbo por que ela começa ("Eliminar este registo?" → Eliminar), a vermelho se destruir dados.
    // Um de cada vez: se já houver um aberto (ex.: erro de um pedido em curso), o seguinte espera que feche.
    confirmar: function (opcoes) {
        const resposta = modalAberto.then(() => mostrarModal(opcoes));
        modalAberto = resposta.catch(() => { }); // uma falha não pode bloquear os seguintes
        return resposta;
    },

    // Erro ou aviso no mesmo modal, só com o botão Fechar, em vez do alert() do browser.
    avisar: (mensagem, titulo = 'Aviso') => appTic.confirmar({ mensagem, titulo, botao: 'Fechar', classe: 'btn-primary', cancelar: null }),

    // Submete um POST (com token anti-forgery) após confirmação. Usado pelos botões "Eliminar" nas grelhas.
    postConfirm: async function (url, message) {
        if (message && !await appTic.confirmar(message)) return;
        const form = document.createElement('form');
        form.method = 'post';
        form.action = url;
        const input = document.createElement('input');
        input.type = 'hidden';
        input.name = '__RequestVerificationToken';
        input.value = appTic.token();
        form.appendChild(input);
        document.body.appendChild(form);
        form.submit();
    },

    postJson: async function (url, body) {
        const res = await fetch(url, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': appTic.token() },
            body: JSON.stringify(body)
        });
        if (!res.ok) throw new Error(await res.text() || res.statusText);
        return res.json();
    },

    // Indicador que bloqueia a página (#carregamento, _Layout) até a seguinte estar pronta. Não se fecha com cliques nem com o teclado.
    carregar: function (mostrar = true) {
        const el = document.getElementById('carregamento');
        if (!el) return;
        el.hidden = !mostrar;
        for (const irmao of document.body.children) if (irmao !== el) irmao.inert = mostrar;
        if (mostrar) el.focus();
    },

    // Exportação Excel nas grelhas Syncfusion (toolbar "ExcelExport").
    gridToolbarClick: function (args) {
        if (args.item.id.endsWith('_excelexport')) this.excelExport();
    }
};

// Botões com data-post-url (e data-confirm): POST com confirmação. Usado nos templates das grelhas Syncfusion, cujo
// motor de templates troca as aspas simples de um onclick="...('...')" por aspas duplas e parte o atributo.
document.addEventListener('click', function (e) {
    const el = e.target.closest('[data-post-url]');
    if (!el) return;
    e.preventDefault();
    appTic.postConfirm(el.dataset.postUrl, el.dataset.confirm);
});

// Formulários com data-confirmar (no form ou no botão que submete): pede confirmação e só depois submete.
// data-desativar: desativa os botões ao submeter, para não enviar duas vezes.
let submissaoConfirmada = null;
document.addEventListener('submit', async function (e) {
    if (e.defaultPrevented) return;
    const form = e.target, botao = e.submitter;
    const mensagem = botao?.dataset.confirmar || form.dataset.confirmar;
    if (mensagem && submissaoConfirmada !== form) {
        e.preventDefault();
        if (!await appTic.confirmar(mensagem)) return;
        submissaoConfirmada = form;
        try { form.requestSubmit(botao); } finally { submissaoConfirmada = null; }
        return;
    }
    if ('carregar' in form.dataset) appTic.carregar();
    // Só depois de o browser recolher os dados: um botão desativado não envia o seu name/value.
    if ('desativar' in form.dataset) setTimeout(() => form.querySelectorAll('button[type=submit]').forEach(b => { b.disabled = true; }));
});

// Ligações com data-carregar: bloqueiam a página até a seguinte abrir (exceto se abrirem noutro separador).
document.addEventListener('click', function (e) {
    if (e.defaultPrevented || e.button || e.ctrlKey || e.shiftKey || e.metaKey || e.altKey) return;
    if (e.target.closest('a[data-carregar]')) appTic.carregar();
});

// Com o indicador visível, as teclas não fazem nada (Esc cancelaria o pedido em curso); F5 continua a funcionar.
document.addEventListener('keydown', function (e) {
    if (document.getElementById('carregamento')?.hidden === false && e.key !== 'F5' && !e.ctrlKey && !e.metaKey) e.preventDefault();
}, true);

// Página que já abre com o indicador (ViewData["Carregamento"]): tira-o quando tudo estiver carregado e as grelhas desenhadas.
if (document.getElementById('carregamento')?.hidden === false) appTic.carregar();
window.addEventListener('load', function () {
    const limite = Date.now() + 15000;
    (function verificar() {
        const pronta = [...document.querySelectorAll('.e-grid')].every(g => g.querySelector('.e-gridcontent .e-row, .e-gridcontent .e-emptyrow'));
        if (pronta || Date.now() > limite) appTic.carregar(false); else setTimeout(verificar, 50);
    })();
});
// Voltar atrás no browser repõe a página como ficou, com o indicador visível.
window.addEventListener('pageshow', e => { if (e.persisted) appTic.carregar(false); });

// Textos das grelhas Syncfusion em português (substitui os textos por omissão en-US, sem exigir dados CLDR).
if (window.ej) {
    ej.base.L10n.load({
        'en-US': {
            grid: {
                EmptyRecord: 'Sem registos', Search: 'Pesquisar', Excelexport: 'Exportar Excel',
                FilterButton: 'Filtrar', ClearButton: 'Limpar', SelectAll: 'Selecionar tudo', Blanks: 'Vazios',
                SortAscending: 'Ordenar ascendente', SortDescending: 'Ordenar descendente', ClearFilter: 'Limpar filtro',
                TextFilter: 'Filtros de texto', NumberFilter: 'Filtros numéricos', DateFilter: 'Filtros de data',
                OKButton: 'OK', CancelButton: 'Cancelar', NoResult: 'Sem resultados', Equal: 'Igual', NotEqual: 'Diferente',
                Contains: 'Contém', StartsWith: 'Começa por', EndsWith: 'Termina em', LessThan: 'Menor que',
                GreaterThan: 'Maior que', CustomFilter: 'Filtro personalizado'
            },
            pager: {
                currentPageInfo: '{0} de {1} páginas', totalItemsInfo: '({0} registos)', firstPageTooltip: 'Primeira página',
                lastPageTooltip: 'Última página', nextPageTooltip: 'Página seguinte', previousPageTooltip: 'Página anterior',
                pagerDropDown: 'Registos por página', totalItemInfo: '({0} registo)'
            },
            dropdowns: { noRecordsTemplate: 'Sem registos', actionFailureTemplate: 'Erro ao carregar' },
            datepicker: { today: 'Hoje', placeholder: 'dd/mm/aaaa' },
            timepicker: { placeholder: 'hh:mm' }
        }
    });
}
