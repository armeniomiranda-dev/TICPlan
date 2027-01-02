// Cruzamento do plano de operação com o GTFS: filtrar por resultado e gravar o trip_id nos horários.
// Só se assinalam os horários por avaliar (hora diferente ou sem dias em comum); os de hora igual aplicam-se todos de uma vez.
function cruzCarregar() { this.isRowSelectable = linha => linha.Avaliar; }

function cruzEscolhidos() {
    return document.getElementById('gridCruzamento').ej2_instances[0].getSelectedRecords().filter(l => l.Avaliar);
}

function cruzEscolha() {
    const botao = document.getElementById('aplicarEscolhidos');
    if (!botao) return;
    const n = cruzEscolhidos().length;
    botao.disabled = n === 0;
    document.getElementById('numEscolhidos').textContent = n;
}

(function () {
    const dados = window.cruzamentoGtfs;

    async function aplicar(escolhidos, mensagem) {
        if (!await appTic.confirmar({ mensagem, botao: 'Aplicar' })) return;
        appTic.carregar();
        try {
            await appTic.postJson(dados.url, { PlanoId: dados.planoId, Escolhidos: escolhidos });
            location.reload();
        } catch (e) {
            appTic.carregar(false);
            appTic.avisar(e.message, 'Não foi possível aplicar');
        }
    }

    const aviso = n => n > 0 ? ` ${n} já têm outro trip_id, que será substituído.` : '';
    document.getElementById('aplicarIguais')?.addEventListener('click', () =>
        aplicar(null, `Gravar o trip_id do GTFS em ${dados.iguais} horário(s) com hora igual?${aviso(dados.substituir)}`));
    document.getElementById('aplicarEscolhidos')?.addEventListener('click', () => {
        const linhas = cruzEscolhidos();
        aplicar(linhas.map(l => ({ HorarioId: l.HorarioId, TripId: l.TripId })),
            `Gravar o trip_id do GTFS em ${linhas.length} horário(s) escolhido(s), mantendo as horas que têm?${aviso(linhas.filter(l => l.Atual).length)}`);
    });

    const estados = [...document.querySelectorAll('[data-estado]')];
    estados.forEach(b => b.addEventListener('click', () => {
        const grelha = document.getElementById('gridCruzamento').ej2_instances[0];
        const ligar = b.getAttribute('aria-pressed') !== 'true';
        estados.forEach(x => { x.setAttribute('aria-pressed', x === b && ligar); x.classList.toggle('opacity-50', ligar && x !== b); });
        if (ligar) grelha.filterByColumn('Estado', 'equal', b.dataset.estado); else grelha.clearFiltering(['Estado']);
    }));
})();
