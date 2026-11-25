(() => {
    'use strict';

    const root = document.getElementById('simulacao');
    const el = id => document.getElementById(id);
    const ordemSaida = SimulacaoPlanta.ordemSaida;
    const numerosCais = SimulacaoPlanta.cais.map(c => c.id);
    const caisPorId = new Map(SimulacaoPlanta.cais.map(c => [c.id, c]));
    const codigo = SimulacaoPlanta.codigo;
    // v2: os cais passaram a seguir a planta do piso 0 (C1–C8 e P1–P30); os zonamentos guardados antes não servem.
    const CHAVE_CONFIG = 'apptic.simulacao.zonamento.v2';
    const nomesModo = { Livre: 'livre (qualquer cais)', Regiao: 'por região', Permanencia: 'por tempo de permanência', Atrasos: 'curta / média / longa com atrasos' };
    const paleta = ['#06b6d4', '#ec4899', '#84cc16', '#f97316', '#8b5cf6', '#14b8a6', '#f43f5e', '#0ea5e9'];
    const canvas = el('sim-canvas');
    const ctx = canvas.getContext('2d');
    // Tamanho lógico da planta (coordenadas de SimulacaoPlanta); o buffer do canvas acompanha a densidade do ecrã para o texto ficar nítido.
    const LARGURA_MAPA = canvas.width;
    const ALTURA_MAPA = canvas.height;
    function ajustarResolucao() {
        const escala = Math.max(1, Math.min(3, window.devicePixelRatio || 1));
        const largura = Math.round(LARGURA_MAPA * escala);
        if (canvas.width !== largura) {
            canvas.width = largura;
            canvas.height = Math.round(ALTURA_MAPA * escala);
        }
        ctx.setTransform(canvas.width / LARGURA_MAPA, 0, 0, canvas.height / ALTURA_MAPA, 0, 0);
    }
    ajustarResolucao();

    const FONTE_ROTULO = 'bold 13px system-ui, "Segoe UI", sans-serif';
    const ALTURA_PASTILHA = 19;
    const LARGURA_MAX_PASTILHA = 76;

    /** Textos possíveis para a circulação, do mais completo ao mais curto (N1016-4-2335…-00 → N1016). */
    function rotulosDe(v) {
        const id = String(v.ViagemId);
        const curto = id.split(/[-#:\s]/)[0] || id;
        return curto === id ? [id] : [id, curto];
    }

    /** Corta com reticências o que não cabe na largura máxima (nunca comprime as letras). */
    function caber(texto, larguraMax) {
        ctx.font = FONTE_ROTULO;
        if (ctx.measureText(texto).width <= larguraMax - 10) return texto;
        let t = texto;
        while (t.length > 1 && ctx.measureText(`${t}…`).width > larguraMax - 10) t = t.slice(0, -1);
        return `${t}…`;
    }

    /**
     * Coloca os rótulos das circulações sem se sobreporem: cada um tenta a posição de base com o texto completo,
     * depois com o curto, e só então se afasta em filas (para cima nos cais da espinha, para baixo nos de embarque),
     * ligado ao cais por uma linha-guia.
     */
    function colocarRotulos(pedidos) {
        const ocupados = [];
        const colide = r => r.x < 2 || r.y < 2 || r.x + r.w > LARGURA_MAPA - 2 || r.y + r.h > ALTURA_MAPA - 2
            || ocupados.some(o => r.x < o.x + o.w + 3 && o.x < r.x + r.w + 3 && r.y < o.y + o.h + 2 && o.y < r.y + r.h + 2);
        ctx.font = FONTE_ROTULO;
        const colocados = [];
        for (const p of pedidos) {
            // Só textos que cabem inteiros; cortar com reticências fica para quando nem o curto cabe.
            const inteiros = p.textos.filter(t => caber(t, LARGURA_MAX_PASTILHA) === t);
            const textos = inteiros.length ? inteiros : [caber(p.textos.at(-1), LARGURA_MAX_PASTILHA)];
            let escolhido = null;
            for (let fila = 0; fila < 4 && !escolhido; fila++) {
                for (const t of textos) {
                    const w = ctx.measureText(t).width + 10;
                    const cy = p.y + fila * p.passo;
                    const r = { x: p.x - w / 2, y: cy - ALTURA_PASTILHA / 2, w, h: ALTURA_PASTILHA, texto: t, cy, fila };
                    if (!colide(r)) { escolhido = r; break; }
                }
            }
            if (!escolhido) continue; // sem espaço nenhum: o ID continua no painel de cais e ao clicar.
            ocupados.push(escolhido);
            colocados.push({ ...p, r: escolhido });
        }
        return colocados;
    }

    function desenharRotulos(colocados) {
        for (const { r, x, y, ancora, cor: corBorda } of colocados) {
            if (r.fila > 0) {
                ctx.strokeStyle = corBorda;
                ctx.lineWidth = 1;
                ctx.beginPath();
                ctx.moveTo(ancora.x, ancora.y);
                ctx.lineTo(x, r.cy > y ? r.y : r.y + r.h);
                ctx.stroke();
            }
            ctx.fillStyle = 'rgba(2,6,23,.92)';
            ctx.strokeStyle = corBorda;
            ctx.lineWidth = 1;
            ctx.beginPath();
            if (ctx.roundRect) ctx.roundRect(r.x, r.y, r.w, r.h, 4); else ctx.rect(r.x, r.y, r.w, r.h);
            ctx.fill();
            ctx.stroke();
            ctx.font = FONTE_ROTULO;
            ctx.fillStyle = '#f8fafc';
            ctx.textAlign = 'center';
            ctx.textBaseline = 'middle';
            ctx.fillText(r.texto, x, r.cy + 1);
            ctx.textBaseline = 'alphabetic';
        }
    }

    let viagens = [];
    let alocacoes = new Map();
    let tempo = 0;
    let emExecucao = false;
    let ultimoFrame = null;
    let carregamento = null;
    let caisSelecionado = null;
    let tokenTerminal = null;
    let versaoPlaneamento = 0;
    let temporizadorPlaneamento = null;
    let assinaturaPainel = '';
    let assinaturaPainelPublico = '';
    let filas = new Map();
    let filasDe = null;
    let indicadoresDe = null;
    let versaoComparacao = 0;
    let config = carregarConfig();

    /** Zonamento (modo e tipologias dos cais): fica guardado neste browser, nunca na base de dados. */
    function carregarConfig() {
        const atrasosOmissao = { intensidade: 'media', entrada: 3, saida: 3, embarque: 3, semente: 1 };
        const omissao = { modo: 'Regiao', esquemas: SimulacaoPlaneador.esquemasPorOmissao(ordemSaida), atrasos: atrasosOmissao };
        try {
            const guardado = JSON.parse(globalThis.localStorage?.getItem(CHAVE_CONFIG) ?? 'null');
            const esquemaValido = e => Array.isArray(e?.categorias) && e.categorias.length > 0 && e.cais && typeof e.cais === 'object';
            if (guardado && Object.hasOwn(omissao.esquemas, guardado.modo)) {
                // Mantém os esquemas guardados válidos; os que faltam (ex.: o modo Livre, acrescentado depois) vêm da predefinição.
                const esquemas = Object.fromEntries(Object.entries(omissao.esquemas)
                    .map(([m, e]) => [m, esquemaValido(guardado.esquemas?.[m]) ? guardado.esquemas[m] : e]));
                // No zonamento livre todos os cais operacionais são da única categoria, mesmo os ativados depois.
                for (const n of numerosCais) esquemas.Livre.cais[n] = esquemas.Livre.categorias[0].id;
                // Os cais operacionais mudaram no backoffice desde que o zonamento foi guardado: os que entraram
                // recebem a categoria da predefinição (se ainda existir), para não ficarem fora dos planos.
                if (String(guardado.cais ?? '') !== String(numerosCais)) {
                    for (const [m, e] of Object.entries(esquemas)) {
                        for (const n of numerosCais) {
                            const predefinida = omissao.esquemas[m].cais[n];
                            if (!SimulacaoPlaneador.categoriaDe(e, e.cais[n]) && SimulacaoPlaneador.categoriaDe(e, predefinida))
                                e.cais[n] = predefinida;
                        }
                    }
                }
                const atrasos = { ...atrasosOmissao, ...(guardado.atrasos && typeof guardado.atrasos === 'object' ? guardado.atrasos : {}) };
                if (esquemaValido(esquemas[guardado.modo])) return { modo: guardado.modo, esquemas, atrasos };
            }
        } catch { /* configuração ilegível: usa a predefinida */ }
        return omissao;
    }

    function guardarConfig() {
        try { globalThis.localStorage?.setItem(CHAVE_CONFIG, JSON.stringify({ ...config, cais: numerosCais })); } catch { /* sem armazenamento local */ }
    }

    const esquema = () => config.esquemas[config.modo];
    const categoria = id => SimulacaoPlaneador.categoriaDe(esquema(), id);
    const cor = id => categoria(id)?.cor ?? '#64748b';
    const rotulo = id => categoria(id)?.nome ?? 'Não atribuída';
    const caisDe = id => SimulacaoPlaneador.caisDaCategoria(esquema(), id);
    /** Permanência prevista (horário publicado), mesmo quando o modo com atrasos alterou as horas simuladas. */
    const minutosDe = v => ((v.Previsto?.fim ?? v.FimSegundos) - (v.Previsto?.inicio ?? v.InicioSegundos)) / 60;
    const modoAtrasos = () => config.modo === 'Atrasos';
    /** A partir de quantos minutos um atraso conta como atraso (no painel e nos totais); abaixo disso está "a horas". */
    const LIMIAR_ATRASO = 3;

    /** Volta às horas do horário publicado (ao sair do modo com atrasos ou antes de um plano normal). */
    function restaurarHorarios() {
        for (const v of viagens) {
            if (!v.simulado) continue;
            v.InicioSegundos = v.Previsto.inicio;
            v.FimSegundos = v.Previsto.fim;
            v.simulado = null;
        }
    }

    /**
     * Zona simulada num modo de zonamento: a escolhida à mão nesse modo ou, sem escolha, a automática
     * (a categoria da circulação, por região, a do tempo de paragem, por permanência, ou a única categoria, no livre).
     */
    function zonaNoModo(v, modo) {
        const e = config.esquemas[modo];
        const existe = id => SimulacaoPlaneador.categoriaDe(e, id) !== null;
        const manual = v.manual[modo];
        if (manual !== undefined) return manual === '' || existe(manual) ? manual : '';
        if (e.criterio === 'Livre') return e.categorias[0]?.id ?? '';
        if (e.criterio === 'Permanencia') return SimulacaoPlaneador.categoriaPorPermanencia(e, minutosDe(v));
        return existe(v.Categoria ?? '') ? v.Categoria : '';
    }

    const zonaDe = v => zonaNoModo(v, config.modo);

    /** [1, 2, 3, 4, 9] → "C1–C4, P1". */
    const formatarCais = SimulacaoPlanta.formatarCais;

    /** Tempos da matriz de um cais: "entrada → cais 19 s · cais → saída 63 s · entrada direta". */
    function temposCais(id) {
        const c = caisPorId.get(id);
        if (!c) return '';
        const s = valor => `${Math.round(valor)} s`;
        return `entrada → cais ${s(c.tempoEntrada)} · cais → saída ${s(c.tempoSaida)} · ` +
            (c.marchaAtras ? `marcha atrás (${s(c.manobra)} a ocupar o canal)` : 'entrada direta');
    }

    function filasAtuais() {
        if (filasDe !== alocacoes) {
            filas = SimulacaoPlanta.filas(viagens
                .filter(v => alocacoes.get(v.Id) != null && v.FimSegundos > v.InicioSegundos)
                .map(v => ({ id: v.Id, cais: caisPorId.get(alocacoes.get(v.Id)), inicio: v.InicioSegundos, fim: v.FimSegundos })));
            filasDe = alocacoes;
        }
        return filas;
    }

    function hora(segundos) {
        const dia = Math.floor(segundos / 86400);
        const valor = ((Math.floor(segundos) % 86400) + 86400) % 86400;
        const texto = [Math.floor(valor / 3600), Math.floor(valor % 3600 / 60), valor % 60].map(n => String(n).padStart(2, '0')).join(':');
        return texto + (dia < 0 ? ' (dia anterior)' : dia > 0 ? ' (dia seguinte)' : '');
    }

    /** "HH:mm[:ss]" → segundos do dia, ou null se inválido. */
    function lerHora(valor) {
        const partes = /^(\d{1,2}):(\d{2})(?::(\d{2}))?$/.exec(valor ?? '');
        if (!partes) return null;
        const [h, m, s] = [Number(partes[1]), Number(partes[2]), Number(partes[3] ?? 0)];
        if (h > 23 || m > 59 || s > 59) return null;
        return h * 3600 + m * 60 + s;
    }

    /** Hora (segundos do dia) de um TimePicker Syncfusion do despacho; null se vazio ou inválido. */
    function lerCampoHora(id) {
        const valor = el(id)?.ej2_instances?.[0]?.value;
        if (valor instanceof Date && !isNaN(valor)) return valor.getHours() * 3600 + valor.getMinutes() * 60 + valor.getSeconds();
        return lerHora(el(id)?.value);
    }

    /** Coloca a hora (segundos, dá a volta às 24 h) num TimePicker Syncfusion do despacho. */
    function definirCampoHora(id, segundos) {
        const valor = ((Math.floor(segundos) % 86400) + 86400) % 86400;
        const data = new Date();
        data.setHours(Math.floor(valor / 3600), Math.floor(valor % 3600 / 60), valor % 60, 0);
        const picker = el(id)?.ej2_instances?.[0];
        if (picker) picker.value = data;
        else el(id).value = hora(valor);
    }

    function texto(tag, valor, classe) {
        const elemento = document.createElement(tag);
        elemento.textContent = valor;
        if (classe) elemento.className = classe;
        return elemento;
    }

    function adicionarEvento(mensagem, erro = false) {
        const eventos = el('sim-events');
        if (!eventos) return;
        const linha = document.createElement('div');
        linha.className = `sim-event-entry${erro ? ' error' : ''}`;
        linha.textContent = `[${hora(tempo)}] ${mensagem}`;
        eventos.prepend(linha);
        while (eventos.children.length > 80) eventos.removeChild(eventos.lastChild);
    }

    function mostrarAlertaLotacao(mensagem) {
        const alerta = el('sim-overflow-alert');
        const textoAlerta = el('sim-overflow-text');
        if (!alerta || !textoAlerta) return;
        textoAlerta.textContent = mensagem;
        alerta.hidden = false;
    }

    function esconderAlertaLotacao() {
        const alerta = el('sim-overflow-alert');
        if (alerta) alerta.hidden = true;
    }

    function caisPermitidos(zona) {
        const o = SimulacaoPlaneador.opcoes(esquema(), zona, ordemSaida);
        return [...o.primarios, ...o.reserva, ...o.outros];
    }

    /** Cais que não pode mudar ao replanear: atracado manualmente ou já ocupado à hora simulada. */
    function caisFixo(v) {
        const atual = alocacoes.get(v.Id);
        const fixo = v.caisAtracado ?? (tempo > 0 && v.InicioSegundos <= tempo && tempo < v.FimSegundos ? atual : null);
        return fixo != null && caisPermitidos(zonaDe(v)).includes(fixo) ? fixo : null;
    }

    function agendarPlaneamento() {
        clearTimeout(temporizadorPlaneamento);
        temporizadorPlaneamento = setTimeout(() => planear(), 300);
    }

    /** Planeamento do dia com Otimização: devolve a promessa do plano (ou null se falhou). */
    async function planear() {
        clearTimeout(temporizadorPlaneamento);
        invalidarComparacao();
        const versao = ++versaoPlaneamento;
        if (modoAtrasos()) return planearAtrasos(versao);
        restaurarHorarios();
        const candidatas = viagens
            .filter(v => categoria(zonaDe(v)) && v.FimSegundos > v.InicioSegundos)
            .map(v => ({
                AutocarroId: v.Id,
                Categoria: zonaDe(v),
                ChegadaMinutos: Math.floor(v.InicioSegundos / 60),
                PartidaMinutos: Math.max(Math.floor(v.InicioSegundos / 60) + 1, Math.ceil(v.FimSegundos / 60)),
                CaisFixo: caisFixo(v)
            }));

        if (candidatas.length === 0) {
            alocacoes = new Map();
            el('sim-plan').disabled = !viagens.length;
            esconderAlertaLotacao();
            el('sim-status').textContent = `${viagens.length} circulações · nenhuma com zona para planear.`;
            atualizar();
            return null;
        }

        el('sim-plan').disabled = true;
        el('sim-status').textContent = `A otimizar o plano do dia com Otimização (${candidatas.length} autocarros)...`;
        try {
            const plano = await pedidoTerminal('planear-dia', 'POST', SimulacaoPlaneador.pedido(esquema(), candidatas, ordemSaida));
            if (versao !== versaoPlaneamento) return null;

            const mapa = new Map(candidatas.map(c => [c.AutocarroId, null]));
            for (const alocacao of plano.Alocacoes ?? [])
                mapa.set(alocacao.AutocarroId, alocacao.Cais);
            alocacoes = mapa;

            const semCais = viagens.filter(v => (plano.SemCais ?? []).includes(v.Id));
            el('sim-status').textContent =
                `Plano Otimização (${nomesModo[config.modo]}): ${candidatas.length - semCais.length} com cais, ${semCais.length} sem cais` +
                (plano.Otimo ? ' (ótimo).' : ' (melhor solução encontrada no limite de tempo).');
            if (semCais.length)
                mostrarAlertaLotacao(`${semCais.length} sem cais no plano: ${semCais.map(v => `${v.ViagemId} (${hora(v.InicioSegundos)})`).join(', ')}`);
            else
                esconderAlertaLotacao();
            adicionarEvento(`[Otimização] Plano do dia: ${candidatas.length - semCais.length}/${candidatas.length} com cais.`);
            atualizar();
            return plano;
        } catch (erro) {
            if (versao !== versaoPlaneamento) return null;
            alocacoes = SimulacaoPlaneador.alocar(viagens.map(v => ({ ...v, zona: zonaDe(v) })), esquema(), ordemSaida);
            el('sim-status').textContent = 'Plano provisório pela regra do primeiro cais livre (Otimização indisponível).';
            mostrarAlertaLotacao(`Otimização indisponível: ${erro.message}`);
            adicionarEvento(`[Otimização] Falha no planeamento: ${erro.message}`, true);
            atualizar();
            return null;
        } finally {
            if (versao === versaoPlaneamento) el('sim-plan').disabled = false;
        }
    }

    /**
     * Modo com atrasos: gera um atraso à chegada para cada viagem e pede ao OR-Tools as horas reais de entrada e
     * saída e o cais (entrada e saída únicas, embarque mínimo para recuperar atraso). Quem já entrou à hora simulada
     * fica com o cais e a hora de entrada; quem já saiu também fica com a hora de saída.
     */
    async function planearAtrasos(versao) {
        const a = config.atrasos;
        const atrasos = SimulacaoPlaneador.gerarAtrasos(viagens, a.intensidade, a.semente);
        const anteriores = alocacoes;
        const candidatas = [];
        for (const v of viagens) {
            if (!categoria(zonaDe(v)) || v.Previsto.fim <= v.Previsto.inicio) continue;
            const chegada = Math.floor(v.Previsto.inicio / 60);
            const partida = Math.max(chegada + 1, Math.ceil(v.Previsto.fim / 60));
            const cais = anteriores.get(v.Id) ?? null;
            const entrou = v.simulado && cais != null && tempo > 0 && v.InicioSegundos <= tempo;
            const saiu = entrou && v.FimSegundos <= tempo;
            const caisFixo = entrou ? (v.caisAtracado ?? cais) : null;
            const chegadaFixa = entrou ? Math.floor(v.InicioSegundos / 60) : null;
            candidatas.push({
                AutocarroId: v.Id,
                Categoria: zonaDe(v),
                EtaMinutos: chegada + (atrasos.get(v.Id) ?? 0),
                ChegadaPrevistaMinutos: chegada,
                PartidaPrevistaMinutos: partida,
                Parte: v.Parte !== false,
                PermanenciaMinimaMinutos: Math.max(0, Number(a.embarque) || 0),
                CaisFixo: caisFixo,
                ChegadaFixaMinutos: chegadaFixa,
                PartidaFixaMinutos: saiu ? Math.max(chegadaFixa + 1, Math.ceil(v.FimSegundos / 60)) : null,
                CaisAnterior: cais
            });
        }

        if (candidatas.length === 0) {
            restaurarHorarios();
            alocacoes = new Map();
            el('sim-plan').disabled = !viagens.length;
            esconderAlertaLotacao();
            el('sim-status').textContent = `${viagens.length} circulações · nenhuma com zona para planear.`;
            atualizar();
            return null;
        }

        el('sim-plan').disabled = true;
        el('sim-status').textContent = `A otimizar horas e cais com atrasos simulados (${candidatas.length} autocarros)...`;
        try {
            const corpo = SimulacaoPlaneador.pedidoAtrasos(esquema(), candidatas, ordemSaida,
                Math.max(0, Number(a.entrada) || 0), Math.max(0, Number(a.saida) || 0));
            const plano = await pedidoTerminal('planear-atrasos', 'POST', corpo);
            if (versao !== versaoPlaneamento) return null;

            restaurarHorarios();
            const porId = new Map(viagens.map(v => [v.Id, v]));
            const pedidos = new Map(candidatas.map(c => [c.AutocarroId, c]));
            const mapa = new Map();
            for (const h of plano.Horarios ?? []) {
                const v = porId.get(h.AutocarroId);
                const c = pedidos.get(h.AutocarroId);
                if (!v || !c) continue;
                mapa.set(v.Id, h.Cais ?? null);
                v.InicioSegundos = h.ChegadaMinutos * 60;
                v.FimSegundos = h.PartidaMinutos * 60;
                v.simulado = {
                    eta: c.EtaMinutos * 60,
                    atrasoChegada: c.EtaMinutos - c.ChegadaPrevistaMinutos,
                    espera: h.EsperaEntradaMinutos,
                    atrasoPartida: h.AtrasoPartidaMinutos
                };
            }
            alocacoes = mapa;

            const simuladas = viagens.filter(v => v.simulado);
            const atrasadasChegada = simuladas.filter(v => v.simulado.atrasoChegada >= LIMIAR_ATRASO);
            const atrasadasPartida = simuladas.filter(v => v.Parte !== false && v.simulado.atrasoPartida >= LIMIAR_ATRASO);
            const maximo = Math.max(0, ...simuladas.map(v => v.simulado.atrasoPartida));
            const media = lista => lista.length ? Math.round(lista.reduce((s, x) => s + x, 0) / lista.length) : 0;
            el('sim-atrasos-resumo').textContent =
                `Atraso ≥ ${LIMIAR_ATRASO} min: ${atrasadasChegada.length} chegadas (média ${media(atrasadasChegada.map(v => v.simulado.atrasoChegada))} min) · ` +
                `${atrasadasPartida.length} partidas (média ${media(atrasadasPartida.map(v => v.simulado.atrasoPartida))} min, máx. ${maximo} min)`;

            const semCais = viagens.filter(v => (plano.SemCais ?? []).includes(v.Id));
            el('sim-status').textContent =
                `Plano Otimização (${nomesModo[config.modo]}): ${candidatas.length - semCais.length} com cais, ${semCais.length} sem cais · ` +
                `${simuladas.filter(v => v.simulado.atrasoChegada >= LIMIAR_ATRASO && v.simulado.atrasoPartida < LIMIAR_ATRASO && v.Parte !== false).length} atrasos recuperados no embarque` +
                (plano.Otimo ? ' (ótimo).' : ' (melhor solução encontrada no limite de tempo).');
            if (semCais.length)
                mostrarAlertaLotacao(`${semCais.length} sem cais no plano: ${semCais.map(v => `${v.ViagemId} (${hora(v.InicioSegundos)})`).join(', ')}`);
            else
                esconderAlertaLotacao();
            adicionarEvento(`[Otimização] Plano com atrasos: ${candidatas.length - semCais.length}/${candidatas.length} com cais · ` +
                `${atrasadasPartida.length} partidas atrasadas.`);
            criarLista();
            assinaturaPainelPublico = '';
            atualizar();
            return plano;
        } catch (erro) {
            if (versao !== versaoPlaneamento) return null;
            restaurarHorarios();
            alocacoes = SimulacaoPlaneador.alocar(viagens.map(v => ({ ...v, zona: zonaDe(v) })), esquema(), ordemSaida);
            el('sim-status').textContent = 'Plano provisório pela regra do primeiro cais livre, sem atrasos (Otimização indisponível).';
            mostrarAlertaLotacao(`Otimização indisponível: ${erro.message}`);
            adicionarEvento(`[Otimização] Falha no planeamento com atrasos: ${erro.message}`, true);
            atualizar();
            return null;
        } finally {
            if (versao === versaoPlaneamento) el('sim-plan').disabled = false;
        }
    }

    /**
     * Painel de informação ao público (modo com atrasos): próximas partidas e chegadas à hora simulada,
     * com o cais e o estado (à hora, atrasado, em embarque, partiu). Só redesenha quando muda o minuto ou o plano.
     */
    function renderPainelPublico() {
        const painel = el('sim-painel-publico');
        painel.hidden = !modoAtrasos();
        if (painel.hidden) return;
        const minuto = Math.floor(tempo / 60);
        const assinatura = `${minuto}|${versaoPlaneamento}|${alocacoes.size}`;
        if (assinatura === assinaturaPainelPublico) return;
        assinaturaPainelPublico = assinatura;

        const hm = s => hora(s).slice(0, 5);
        el('sim-painel-relogio').textContent = hm(tempo);
        const simuladas = viagens.filter(v => v.simulado && alocacoes.has(v.Id));
        const caisTexto = v => (alocacoes.get(v.Id) != null ? codigo(alocacoes.get(v.Id)) : '—');
        const linha = (celulas, passou) => {
            const tr = document.createElement('tr');
            if (passou) tr.className = 'passou';
            for (const [valor, classe] of celulas) tr.append(texto('td', valor, classe));
            return tr;
        };

        const partidas = simuladas
            .filter(v => v.Parte !== false && v.FimSegundos > tempo - 5 * 60)
            .sort((x, y) => x.Previsto.fim - y.Previsto.fim || x.Id.localeCompare(y.Id))
            .slice(0, 12)
            .map(v => {
                const s = v.simulado;
                const semCais = alocacoes.get(v.Id) == null;
                let estado;
                if (v.FimSegundos <= tempo) estado = [`Partiu ${hm(v.FimSegundos)}`, 'estado-fim'];
                else if (v.InicioSegundos <= tempo) estado = s.atrasoPartida >= LIMIAR_ATRASO ? [`Embarque · sai ${hm(v.FimSegundos)}`, 'estado-embarque'] : ['Embarque', 'estado-embarque'];
                else if (semCais) estado = ['Cais a confirmar', 'estado-aviso'];
                else if (s.atrasoPartida >= LIMIAR_ATRASO) estado = [`Atrasado · ${hm(v.FimSegundos)} (+${s.atrasoPartida})`, 'estado-atraso'];
                else estado = ['A horas', 'estado-ok'];
                return linha([[hm(v.Previsto.fim), 'hora'], [v.Destino || v.Linha || '—'], [v.Operador], [String(caisTexto(v)), 'cais'], estado],
                    v.FimSegundos <= tempo);
            });

        const chegadas = simuladas
            .filter(v => v.Chega !== false && v.InicioSegundos > tempo - 10 * 60)
            .sort((x, y) => x.Previsto.inicio - y.Previsto.inicio || x.Id.localeCompare(y.Id))
            .slice(0, 12)
            .map(v => {
                const s = v.simulado;
                const atraso = Math.round((v.InicioSegundos - v.Previsto.inicio) / 60);
                let estado;
                if (v.InicioSegundos <= tempo) estado = [`Chegou ${hm(v.InicioSegundos)}`, 'estado-fim'];
                else if (atraso >= LIMIAR_ATRASO) estado = [`Atrasado · ${hm(v.InicioSegundos)} (+${atraso})`, s.espera > 0 ? 'estado-aviso' : 'estado-atraso'];
                else if (atraso < 0) estado = [`Antecipado · ${hm(v.InicioSegundos)}`, 'estado-ok'];
                else estado = ['A horas', 'estado-ok'];
                return linha([[hm(v.Previsto.inicio), 'hora'], [v.Origem || v.Linha || '—'], [v.Operador], [String(caisTexto(v)), 'cais'], estado],
                    v.InicioSegundos <= tempo);
            });

        const vazio = mensagem => {
            const tr = document.createElement('tr');
            const td = texto('td', mensagem, 'estado-fim');
            td.setAttribute('colspan', '5');
            tr.append(td);
            return tr;
        };
        el('sim-painel-partidas').replaceChildren(...(partidas.length ? partidas : [vazio('Sem mais partidas previstas.')]));
        el('sim-painel-chegadas').replaceChildren(...(chegadas.length ? chegadas : [vazio('Sem mais chegadas previstas.')]));

        const proximas = simuladas.filter(v => v.Parte !== false && v.FimSegundos > tempo && v.simulado.atrasoPartida >= LIMIAR_ATRASO)
            .sort((x, y) => x.Previsto.fim - y.Previsto.fim).slice(0, 4);
        el('sim-painel-rodape').textContent = proximas.length
            ? `Informação: ${proximas.map(v => `${v.Operador} ${hm(v.Previsto.fim)} para ${v.Destino || v.Linha || '—'} parte com ${v.simulado.atrasoPartida} min de atraso`).join(' · ')}. Pedimos desculpa pelo incómodo.`
            : 'Informação: todas as próximas partidas estão a horas.';
    }

    function opcao(valor, rotuloOpcao) {
        const option = document.createElement('option');
        option.value = valor;
        option.textContent = rotuloOpcao;
        return option;
    }

    function criarLista() {
        const lista = el('sim-list');
        lista.replaceChildren();
        const extras = viagens.filter(v => v.ForaDoPlano).length;
        el('sim-count').textContent = `${viagens.length - extras} circulações${extras ? ` + ${extras} fora do plano` : ''}`;
        if (!viagens.length) {
            lista.append(texto('p', 'Não existem circulações com horário para esta data.', 'sim-empty'));
            return;
        }

        for (const v of viagens) {
            const artigo = document.createElement('article');
            artigo.className = `sim-trip${v.ForaDoPlano ? ' fora-plano' : ''}`;
            const titulo = document.createElement('div');
            titulo.className = 'sim-trip-heading';
            titulo.append(texto('strong', v.ViagemId), texto('span', v.Operador));
            artigo.append(titulo);
            if (!v.ForaDoPlano)
                artigo.append(texto('small', `${v.Linha || 'Linha não indicada'} · ${v.Origem || 'Origem não indicada'} → ${v.Destino || 'Destino não indicado'}`));

            let horario = `${hora(v.Previsto.inicio)} – ${hora(v.Previsto.fim)}`;
            if (v.PermanenciaEstimada) horario += ' · permanência estimada';
            if (v.Previsto.fim <= v.Previsto.inicio) horario += ' · sem duração para simular';
            else horario += ` · ${Math.round(minutosDe(v))} min`;
            artigo.append(texto('small', horario));
            if (v.simulado) {
                const s = v.simulado;
                const partes = [`Simulado ${hora(v.InicioSegundos).slice(0, 5)} – ${hora(v.FimSegundos).slice(0, 5)}`];
                if (s.atrasoChegada) partes.push(`chega ${s.atrasoChegada > 0 ? '+' : ''}${s.atrasoChegada} min`);
                if (s.espera) partes.push(`espera ${s.espera} min à entrada`);
                if (v.Parte !== false) partes.push(s.atrasoPartida ? `parte +${s.atrasoPartida} min` : 'parte à hora');
                artigo.append(texto('small', partes.join(' · '), s.atrasoPartida ? 'sim-trip-atraso' : ''));
            }
            artigo.append(texto('small', v.ForaDoPlano ? 'Carro fora do plano (despacho)' : `Categoria: ${v.Categoria || 'não indicada'}`));

            const label = texto('label', 'Zona simulada');
            const select = document.createElement('select');
            select.setAttribute('aria-label', `Zona simulada para ${v.ViagemId}`);
            for (const id of ['', ...esquema().categorias.map(c => c.id)]) select.append(opcao(id, rotulo(id)));
            select.value = zonaDe(v);
            select.disabled = v.Previsto.fim <= v.Previsto.inicio;
            select.addEventListener('change', () => { v.manual[config.modo] = select.value; v.caisAtracado = null; agendarPlaneamento(); });
            label.append(select);
            artigo.append(label);
            lista.append(artigo);
        }
    }

    function desenharAutocarro(x, y, angulo, cor) {
        ctx.save();
        ctx.translate(x, y);
        ctx.rotate(angulo);
        const { comprimento: c, largura: l } = SimulacaoPlanta.desenho.autocarro;
        ctx.fillStyle = cor;
        ctx.fillRect(-c / 2, -l / 2, c, l);
        ctx.fillStyle = '#e2e8f0';
        ctx.fillRect(-c / 2 + 7, -l / 2 + 1.5, c - 20, 2.5);
        ctx.fillRect(-c / 2 + 7, l / 2 - 4, c - 20, 2.5);
        ctx.fillStyle = '#0f172a';
        ctx.fillRect(c / 2 - 9, -l / 2 + 2, 4, l - 4);
        ctx.restore();
    }

    function tracar(pontos, fechar = false) {
        ctx.beginPath();
        pontos.forEach((p, i) => (i ? ctx.lineTo(p.x, p.y) : ctx.moveTo(p.x, p.y)));
        if (fechar) ctx.closePath();
    }

    /** Planta do piso 0: canal reto até à saída, cais em dente de serra (C) em baixo e estacionamento em espinha (P) em cima. */
    function pintarMapa(ativos) {
        ajustarResolucao();
        const w = LARGURA_MAPA;
        const h = ALTURA_MAPA;
        const d = SimulacaoPlanta.desenho;
        ctx.clearRect(0, 0, w, h);
        ctx.fillStyle = '#0a0f1d';
        ctx.fillRect(0, 0, w, h);

        ctx.strokeStyle = 'rgba(255,255,255,.035)';
        ctx.lineWidth = 1;
        for (let x = 0; x < w; x += 30) { ctx.beginPath(); ctx.moveTo(x, 0); ctx.lineTo(x, h); ctx.stroke(); }
        for (let y = 0; y < h; y += 30) { ctx.beginPath(); ctx.moveTo(0, y); ctx.lineTo(w, y); ctx.stroke(); }

        // Pátio entre o canal e a espinha, e gare de passageiros por baixo dos cais de embarque.
        tracar(d.patio, true);
        ctx.fillStyle = '#111a2c';
        ctx.fill();
        ctx.fillStyle = '#0f172a';
        ctx.fillRect(d.gare.x, d.gare.y, d.gare.largura, d.gare.altura);
        ctx.strokeStyle = '#334155';
        ctx.strokeRect(d.gare.x, d.gare.y, d.gare.largura, d.gare.altura);

        // Rotunda, ligação à entrada e canal de circulação (linha reta até à saída).
        ctx.beginPath();
        ctx.arc(d.rotunda.x, d.rotunda.y, d.rotunda.raio, 0, Math.PI * 2);
        ctx.fillStyle = '#1e293b';
        ctx.fill();
        ctx.beginPath();
        ctx.arc(d.rotunda.x, d.rotunda.y, d.rotunda.raio * 0.5, 0, Math.PI * 2);
        ctx.fillStyle = '#0f172a';
        ctx.fill();
        ctx.lineJoin = 'round';
        ctx.lineCap = 'butt';
        ctx.strokeStyle = '#1e293b';
        ctx.lineWidth = d.via.largura;
        tracar([{ x: d.portao[0].x, y: d.rotunda.y - d.rotunda.raio * 0.2 }, ...d.portao, { x: d.via.x2, y: d.via.y }]);
        ctx.stroke();
        ctx.setLineDash([10, 10]);
        ctx.strokeStyle = '#38bdf8';
        ctx.lineWidth = 1.5;
        tracar([...d.portao, { x: d.via.x2, y: d.via.y }]);
        ctx.stroke();
        ctx.setLineDash([]);

        // Muro a norte e limite nascente da cobertura (saída).
        ctx.strokeStyle = '#475569';
        ctx.lineWidth = 2;
        tracar(d.muro);
        ctx.stroke();
        ctx.strokeStyle = '#d97706';
        ctx.lineWidth = 3;
        tracar([{ x: d.saida.x, y: d.saida.y1 }, { x: d.saida.x, y: d.saida.y2 }]);
        ctx.stroke();
        ctx.beginPath();
        ctx.arc(d.portao[0].x, d.portao[0].y, 5, 0, Math.PI * 2);
        ctx.fillStyle = '#22c55e';
        ctx.fill();

        ctx.font = 'bold 12px sans-serif';
        ctx.textAlign = 'center';
        ctx.fillStyle = '#94a3b8';
        ctx.fillText('ROTUNDA', d.rotunda.x, d.rotunda.y + d.rotunda.raio + 16);
        ctx.fillStyle = '#22c55e';
        ctx.textAlign = 'left';
        ctx.fillText('ENTRADA', d.portao[0].x + 16, d.portao[0].y + 14);
        // Por baixo do canal, à esquerda da linha de saída (à direita já não há espaço no desenho).
        ctx.fillStyle = '#d97706';
        ctx.textAlign = 'right';
        ctx.fillText('SAÍDA →', d.saida.x - 6, d.via.y + 30);
        ctx.textAlign = 'center';
        ctx.fillStyle = '#64748b';
        ctx.fillText('GARE DE PASSAGEIROS', d.gare.x + d.gare.largura / 2, d.gare.y + d.gare.altura / 2 + 4);

        const posicoes = filasAtuais();
        const ocupante = new Map(ativos.map(a => [alocacoes.get(a.Id), a]));
        const pedidosRotulo = [];
        for (const lugar of SimulacaoPlanta.lugares) {
            const corCais = lugar.ativo ? cor(esquema().cais[lugar.id]) : '#334155';
            const v = lugar.ativo ? ocupante.get(lugar.id) : null;
            ctx.save();
            ctx.translate(lugar.x, lugar.y);
            ctx.rotate(lugar.angulo);
            ctx.fillStyle = !lugar.ativo ? '#0d1422' : v ? '#263c55' : '#172437';
            ctx.strokeStyle = corCais;
            ctx.lineWidth = lugar.id === caisSelecionado ? 3 : lugar.ativo ? 1.5 : 1;
            // Lugares não operacionais (backoffice "Cais do terminal"): a tracejado e fora da simulação.
            ctx.setLineDash(lugar.ativo ? [] : [4, 3]);
            ctx.fillRect(-lugar.comprimento / 2, -lugar.largura / 2, lugar.comprimento, lugar.largura);
            ctx.strokeRect(-lugar.comprimento / 2, -lugar.largura / 2, lugar.comprimento, lugar.largura);
            ctx.restore();
            ctx.setLineDash([]);

            ctx.textAlign = 'center';
            ctx.fillStyle = lugar.ativo ? corCais : '#475569';
            if (lugar.tipo === 'Embarque') {
                ctx.font = 'bold 12px sans-serif';
                ctx.fillText(lugar.nome, lugar.x, lugar.y + 25, 80);
                // Por baixo do cais só o autocarro que lá está (livre fica em branco) ou o aviso de não operacional.
                if (!lugar.ativo) {
                    ctx.fillStyle = '#475569';
                    ctx.font = '11px sans-serif';
                    ctx.fillText('Não operacional', lugar.x, lugar.y + 38, 80);
                } else if (v) {
                    // O ID completo vê-se ao clicar no cais e no painel de cais.
                    pedidosRotulo.push({ textos: rotulosDe(v), x: lugar.x, y: lugar.y + 42, passo: ALTURA_PASTILHA + 3,
                        ancora: { x: lugar.x, y: lugar.y + 30 }, cor: corCais });
                }
            } else {
                // Nome junto à traseira do lugar (lado do muro) e, por cima dele, a circulação que lá está.
                const recuo = lugar.comprimento / 2 + 9;
                const tx = lugar.x - Math.cos(lugar.angulo) * recuo;
                const ty = lugar.y - Math.sin(lugar.angulo) * recuo;
                ctx.font = 'bold 9px sans-serif';
                ctx.fillText(lugar.nome, tx, ty + 3, 40);
                if (v) pedidosRotulo.push({ textos: rotulosDe(v), x: tx, y: ty - 16, passo: -(ALTURA_PASTILHA + 3),
                    ancora: { x: tx, y: ty - 5 }, cor: corCais });
            }
        }

        // Autocarros por cima da planta: na via seguem em fila indiana, sem se sobreporem.
        for (const v of ativos) {
            const posicao = SimulacaoPlanta.posicao(posicoes.get(v.Id), tempo);
            if (posicao) desenharAutocarro(posicao.x, posicao.y, posicao.angulo, v.ForaDoPlano ? '#f43f5e' : cor(zonaDe(v)));
        }

        // Rótulos por último, para nunca ficarem tapados pelos autocarros.
        desenharRotulos(colocarRotulos(pedidosRotulo));
    }

    /** Indicadores do plano do dia; só recalcula quando o plano muda. */
    function renderIndicadores() {
        if (indicadoresDe === alocacoes) return;
        indicadoresDe = alocacoes;
        const grupos = el('sim-kpis');
        const horas = el('sim-kpi-horas');
        grupos.replaceChildren();
        horas.replaceChildren();

        const comDuracao = viagens.filter(v => alocacoes.has(v.Id) && v.FimSegundos > v.InicioSegundos);
        const k = SimulacaoIndicadores.calcular({
            passagens: comDuracao.filter(v => alocacoes.get(v.Id) != null).map(v => ({
                id: v.Id, inicio: v.InicioSegundos, fim: v.FimSegundos, cais: alocacoes.get(v.Id),
                limiteMinutos: categoria(esquema().cais[alocacoes.get(v.Id)])?.ateMinutos ?? null
            })),
            semCais: comDuracao.filter(v => alocacoes.get(v.Id) == null).length,
            totalCais: numerosCais.length,
            filas: filasAtuais()
        });
        el('sim-kpi-nota').textContent = k ? `${k.veiculos} veículos com cais · zonamento ${nomesModo[config.modo]}` : '';
        if (!k) {
            grupos.append(texto('p', 'Sem plano para calcular indicadores.', 'sim-empty'));
            return;
        }

        const num = (valor, casas = 1) => valor.toLocaleString('pt-PT', { minimumFractionDigits: casas, maximumFractionDigits: casas });
        const pct = valor => `${num(valor * 100, 0)} %`;
        const seg = valor => valor >= 90 ? `${num(valor / 60)} min` : `${num(valor, 0)} s`;
        const hh = h => `${String(h).padStart(2, '0')}h`;
        const grupo = (titulo, cartoes) => {
            const secao = document.createElement('div');
            secao.className = 'sim-kpi-grupo';
            const lista = document.createElement('div');
            lista.className = 'sim-kpi-cartoes';
            for (const [nome, valor, detalhe, estado] of cartoes) {
                const cartao = document.createElement('div');
                cartao.className = `sim-kpi${estado ? ` ${estado}` : ''}`;
                cartao.append(texto('span', nome, 'sim-kpi-nome'), texto('strong', valor), texto('small', detalhe));
                lista.append(cartao);
            }
            secao.append(texto('h3', titulo), lista);
            return secao;
        };

        const ocupacao = k.taxaOcupacaoMaxima;
        grupos.append(
            grupo('Rotação e capacidade', [
                ['Índice de rotação', `${num(k.rotacaoDia)} veíc./cais`,
                    `no dia · média ${num(k.rotacaoHora, 2)}/h · pico ${num(k.rotacaoHoraPico, 2)}/h às ${hh(k.horaPico)}`],
                ['Tempo médio de permanência', `${num(k.permanenciaMedia)} min`, `máximo ${num(k.permanenciaMaxima, 0)} min`],
                ['Taxa de ocupação máxima', pct(ocupacao),
                    `${k.ocupacaoMaxima} de ${k.totalCais} cais às ${hora(k.instanteOcupacaoMaxima).slice(0, 5)} · ${num(k.minutosAcimaDoLimiar, 0)} min do dia acima de 90 % (ideal: 85–90 %)`,
                    ocupacao > 0.9 ? 'mau' : ocupacao >= 0.85 ? 'aviso' : 'bom']
            ]),
            grupo('Fluidez e atrito', [
                ['Tempo de fila na entrada', seg(k.filaEntradaMedia), `em média · máximo ${seg(k.filaEntradaMaxima)}`,
                    k.filaEntradaMaxima > 120 ? 'aviso' : ''],
                ['Tempo de fila na saída', seg(k.filaSaidaMedia), `em média · máximo ${seg(k.filaSaidaMaxima)} (antecipação para sair em fila)`,
                    k.filaSaidaMaxima > 120 ? 'aviso' : ''],
                ['Bloqueio do canal por manobras', `${seg(k.bloqueioMedioHora)}/h`,
                    `em média · pior hora ${hh(k.horaBloqueioMaximo)}: ${seg(k.bloqueioMaximoHora)}`],
                ['Taxa de paragem indevida', pct(k.taxaParagemIndevida),
                    `${k.semCais} veículos sem cais no plano (parariam no canal)`, k.semCais ? 'mau' : 'bom']
            ]),
            grupo('Processamento', [
                ['Volume processado na hora de ponta', `${k.throughputPico} veíc./h`,
                    `às ${hh(k.horaPico)} · média ${num(k.throughputMedio)}/h · capacidade teórica ${num(k.capacidadeHora, 0)}/h (${pct(k.usoDaCapacidade)} usada)`,
                    k.usoDaCapacidade > 0.9 ? 'mau' : k.usoDaCapacidade >= 0.85 ? 'aviso' : ''],
                ['Desvio ao tempo previsto', k.desvio == null ? 'n/d' : pct(k.desvio),
                    k.desvio == null ? 'só com categorias com limite de tempo (zonamento por permanência)'
                        : `dos ${k.veiculosComLimite} veículos em cais com limite, os que ficam mais tempo do que o da categoria do cais`,
                    k.desvio == null ? '' : k.desvio > 0.1 ? 'aviso' : 'bom']
            ]));

        const maximo = Math.max(1, ...k.entradasPorHora);
        k.entradasPorHora.forEach((entradas, h) => {
            const coluna = document.createElement('div');
            coluna.className = 'sim-kpi-hora';
            coluna.title = `${hh(h)}: ${entradas} entradas · ocupação máxima ${k.ocupacaoPorHora[h]} de ${k.totalCais} cais`;
            const barra = document.createElement('div');
            barra.className = `sim-kpi-barra${k.ocupacaoPorHora[h] > k.totalCais * 0.9 ? ' mau' : ''}`;
            barra.style?.setProperty('height', `${entradas / maximo * 100}%`);
            const traco = document.createElement('div');
            traco.className = 'sim-kpi-traco';
            traco.style?.setProperty('bottom', `${k.ocupacaoPorHora[h] / k.totalCais * 100}%`);
            const area = document.createElement('div');
            area.className = 'sim-kpi-area';
            area.append(barra, traco);
            coluna.append(texto('span', entradas ? String(entradas) : '', 'sim-kpi-valor'), area, texto('span', String(h).padStart(2, '0')));
            horas.append(coluna);
        });
    }

    /** Planeia (de raiz) e avalia um cenário da comparação; uma falha do servidor fica no resultado. */
    async function avaliarCenario(cenario) {
        const passagens = viagens.map(v => ({
            id: v.Id, inicio: v.Previsto.inicio, fim: v.Previsto.fim,
            zona: cenario.id === 'Livre' ? 'Livre' : zonaNoModo(v, cenario.id)
        }));
        const filasCenario = comCais => SimulacaoPlanta.filas(comCais.map(p => ({ id: p.id, cais: caisPorId.get(p.cais), inicio: p.inicio, fim: p.fim })));
        const base = { cenario, passagens, ordemSaida, totalCais: numerosCais.length, filas: filasCenario };
        const corpo = SimulacaoComparacao.pedido(cenario, passagens, ordemSaida);
        if (!corpo) return SimulacaoComparacao.avaliar({ ...base, plano: { Alocacoes: [], SemCais: [], Otimo: true } });
        try {
            return SimulacaoComparacao.avaliar({ ...base, plano: await pedidoTerminal('planear-dia', 'POST', corpo) });
        } catch (erro) {
            return SimulacaoComparacao.avaliar({ ...base, plano: null, erro: erro.message });
        }
    }

    /** Planeia os três cenários em paralelo sobre as circulações carregadas e mostra os indicadores lado a lado. */
    async function comparar() {
        const versao = ++versaoComparacao;
        const botao = el('sim-cmp-run');
        botao.disabled = true;
        el('sim-cmp-nota').textContent = `A planear 3 cenários com ${viagens.length} circulações...`;
        try {
            const cenarios = SimulacaoComparacao.cenarios(config.esquemas);
            const resultados = await Promise.all(cenarios.map(avaliarCenario));
            if (versao !== versaoComparacao) return;
            renderComparacao(resultados);
            const falhas = resultados.filter(r => r.erro);
            el('sim-cmp-nota').textContent = falhas.length
                ? `Falhou o planeamento de: ${falhas.map(r => `${r.cenario.nome} (${r.erro})`).join(', ')}`
                : `${el('sim-date').value} · ${viagens.length} circulações` +
                  (resultados.some(r => r.otimo === false) ? ' · algum plano ficou no limite de tempo (não provado ótimo)' : ' · todos os planos ótimos');
            adicionarEvento(`[Comparação] ${resultados.map(r => `${r.cenario.nome}: ${r.comCais}/${r.planeadas} com cais`).join(' · ')}`);
        } finally {
            if (versao === versaoComparacao) botao.disabled = !viagens.length;
        }
    }

    function renderComparacao(resultados) {
        const tabela = document.createElement('table');
        tabela.className = 'sim-cmp-tabela';
        const cabecalho = document.createElement('tr');
        cabecalho.append(texto('th', 'Indicador'));
        for (const r of resultados) {
            const th = document.createElement('th');
            th.setAttribute('scope', 'col');
            const marca = document.createElement('span');
            marca.className = 'sim-zona';
            marca.style?.setProperty('--cor', r.cenario.cor);
            th.append(marca, texto('span', r.cenario.nome), texto('small', r.cenario.descricao));
            if (!r.erro && r.planeadas === 0) th.append(texto('small', 'nenhuma circulação tem zona neste zonamento', 'sim-cmp-aviso'));
            cabecalho.append(th);
        }
        const thead = document.createElement('thead');
        thead.append(cabecalho);
        const tbody = document.createElement('tbody');
        let grupo = null;
        for (const linha of SimulacaoComparacao.linhas(resultados)) {
            if (linha.grupo !== grupo) {
                grupo = linha.grupo;
                const tr = document.createElement('tr');
                const th = texto('th', grupo, 'sim-cmp-grupo');
                th.setAttribute('colspan', String(resultados.length + 1));
                tr.append(th);
                tbody.append(tr);
            }
            const tr = document.createElement('tr');
            const nome = document.createElement('th');
            nome.setAttribute('scope', 'row');
            nome.append(texto('span', linha.nome));
            if (linha.ajuda) nome.append(texto('small', linha.ajuda));
            tr.append(nome);
            for (const c of linha.celulas) {
                const td = document.createElement('td');
                if (c.melhor) td.className = 'melhor';
                td.append(texto('strong', c.melhor ? `✓ ${c.texto}` : c.texto));
                if (c.delta) td.append(texto('small', `${c.delta} vs Livre`));
                tr.append(td);
            }
            tbody.append(tr);
        }
        tabela.append(thead, tbody);
        el('sim-cmp-tabela').replaceChildren(tabela);

        const legenda = el('sim-cmp-legenda');
        legenda.replaceChildren(...resultados.filter(r => r.k).map(r => {
            const item = texto('span', r.cenario.nome);
            const marca = document.createElement('span');
            marca.className = 'sim-zona';
            marca.style?.setProperty('--cor', r.cenario.cor);
            item.prepend(marca);
            return item;
        }));
        el('sim-cmp-grafico').innerHTML = SimulacaoComparacao.grafico(resultados);
    }

    /** Os dados ou o zonamento mudaram: a comparação mostrada deixa de corresponder. */
    function invalidarComparacao() {
        versaoComparacao++;
        el('sim-cmp-run').disabled = !viagens.length;
        if (el('sim-cmp-tabela').children.length)
            el('sim-cmp-nota').textContent = 'Os dados ou o zonamento mudaram desde a última comparação; volte a comparar.';
    }

    function atualizar() {
        const ativos = viagens.filter(v => alocacoes.has(v.Id) && v.InicioSegundos <= tempo && tempo < v.FimSegundos);
        const ocupados = ativos.filter(v => alocacoes.get(v.Id) != null);
        const semCais = ativos.filter(v => alocacoes.get(v.Id) == null);

        el('sim-clock').textContent = hora(tempo);
        el('sim-time').value = Math.min(86400, Math.floor(tempo));

        const resumo = el('sim-summary');
        resumo.replaceChildren();
        for (const c of esquema().categorias) {
            const numero = ocupados.filter(v => esquema().cais[alocacoes.get(v.Id)] === c.id).length;
            resumo.append(texto('span', `${c.nome}: ${numero} / ${caisDe(c.id).length}`));
        }
        const foraDaCategoria = ocupados.filter(v => esquema().cais[alocacoes.get(v.Id)] !== zonaDe(v)).length;
        resumo.append(texto('span', `Fora dos cais da sua categoria: ${foraDaCategoria}`));

        el('sim-conflicts').textContent = semCais.length
            ? `Sem cais na simulação (${semCais.length}): ${semCais.map(v => v.ViagemId).join(', ')}`
            : '';

        pintarMapa(ocupados);
        renderPainelCais(ocupados);
        renderPainelPublico();
        renderIndicadores();

        if (caisSelecionado !== null) {
            const v = ocupados.find(a => alocacoes.get(a.Id) === caisSelecionado);
            const tipologia = ` (${rotulo(esquema().cais[caisSelecionado])})`;
            const lugarSel = caisPorId.get(caisSelecionado);
            const tempos = (lugarSel?.alias ? ` Lugar ${lugarSel.codigo} na planta.` : '') + ` Matriz de tempos: ${temposCais(caisSelecionado)}.`;
            el('sim-inspector').textContent = (v
                ? `Cais ${codigo(caisSelecionado)}${tipologia}: ${v.ViagemId} · ${v.Operador} · ${rotulo(zonaDe(v))} · ${hora(v.InicioSegundos)} – ${hora(v.FimSegundos)}${v.caisAtracado ? ' · atracado' : ''}.`
                : `Cais ${codigo(caisSelecionado)}${tipologia}: livre na simulação.`) + tempos;
        }
    }

    /** Painel de cais à hora simulada; só redesenha quando a ocupação muda. */
    function renderPainelCais(ocupados) {
        const painel = el('sim-bays');
        const porCais = new Map(ocupados.map(v => [alocacoes.get(v.Id), v]));
        const assinatura = SimulacaoPlanta.cais.map(c => `${c.id}:${porCais.get(c.id)?.Id ?? ''}:${porCais.get(c.id)?.caisAtracado ?? ''}:${porCais.get(c.id) ? zonaDe(porCais.get(c.id)) : ''}`).join('|');
        if (assinatura === assinaturaPainel) return;
        assinaturaPainel = assinatura;

        painel.replaceChildren();
        for (const c of SimulacaoPlanta.cais) {
            const v = porCais.get(c.id);
            const linha = document.createElement('div');
            linha.className = 'sim-bay-row';
            const estado = v ? (v.caisAtracado ? 'Atracado' : 'Ocupado') : 'Livre';
            const detalhe = v ? `${v.ViagemId} · ${rotulo(zonaDe(v))}${v.ForaDoPlano ? ' · fora do plano' : ''}` : 'Disponível';
            linha.append(texto('span', `${c.nome}${c.alias ? ` (${c.codigo})` : ''} · ${estado}`), texto('span', detalhe));
            painel.append(linha);
        }
        el('sim-bay-count').textContent = `${ocupados.length} / ${SimulacaoPlanta.cais.length}`;
    }

    async function garantirTokenTerminal() {
        if (tokenTerminal) return tokenTerminal;
        const resposta = await fetch('/api/terminal/antiforgery', { headers: { Accept: 'application/json' }, cache: 'no-store', credentials: 'same-origin' });
        if (!resposta.ok) throw new Error('Não foi possível obter token de segurança do terminal.');
        const json = await resposta.json();
        tokenTerminal = json.Token;
        return tokenTerminal;
    }

    async function pedidoTerminal(caminho, metodo = 'GET', corpo = null) {
        const opcoes = {
            method: metodo,
            headers: { Accept: 'application/json' },
            cache: 'no-store',
            credentials: 'same-origin'
        };

        if (metodo !== 'GET') {
            opcoes.headers['Content-Type'] = 'application/json';
            opcoes.headers.RequestVerificationToken = await garantirTokenTerminal();
            opcoes.body = JSON.stringify(corpo ?? {});
        }

        const resposta = await fetch(`/api/terminal/${caminho}`, opcoes);
        const json = resposta.headers.get('content-type')?.includes('application/json') ? await resposta.json() : null;
        if (!resposta.ok) throw new Error(json?.Mensagem || `Falha HTTP ${resposta.status}.`);
        return json;
    }

    function parar() {
        emExecucao = false;
        ultimoFrame = null;
        el('sim-play').textContent = 'Iniciar';
    }

    function frame(agora) {
        if (emExecucao) {
            if (ultimoFrame !== null) tempo = Math.min(86400, tempo + (agora - ultimoFrame) / 1000 * Number(el('sim-speed').value));
            ultimoFrame = agora;
            if (tempo >= 86400) parar();
            atualizar();
        }
        requestAnimationFrame(frame);
    }

    async function carregar() {
        if (carregamento) carregamento.abort();
        carregamento = new AbortController();
        const pedido = carregamento;

        parar();
        versaoPlaneamento++;
        viagens = [];
        alocacoes = new Map();
        tempo = 0;
        criarLista();
        atualizar();
        invalidarComparacao();

        ['sim-play', 'sim-reset', 'sim-time', 'sim-bulk-apply', 'sim-plan'].forEach(id => { el(id).disabled = true; });
        const status = el('sim-status');
        status.className = 'sim-status';
        status.textContent = 'A carregar circulações...';

        try {
            if (!el('sim-date').value) throw new Error('Selecione uma data.');
            const url = new URL(root.dataset.url, window.location.href);
            url.searchParams.set('data', el('sim-date').value);
            const resposta = await fetch(url, { signal: pedido.signal, headers: { Accept: 'application/json' }, cache: 'no-store', credentials: 'same-origin' });
            if (!resposta.ok || !resposta.headers.get('content-type')?.includes('application/json'))
                throw new Error('Não foi possível carregar os dados. Confirme a sessão e tente novamente.');

            const dados = await resposta.json();
            if (pedido !== carregamento) return;

            viagens = dados.map(v => ({
                ...v, manual: {}, caisAtracado: null, simulado: null,
                Previsto: { inicio: v.InicioSegundos, fim: v.FimSegundos }
            }));
            criarLista();
            ['sim-play', 'sim-reset', 'sim-time', 'sim-bulk-apply', 'sim-plan'].forEach(id => { el(id).disabled = false; });

            const semCategoria = viagens.filter(v => !zonaDe(v)).length;
            await planear();
            if (semCategoria)
                adicionarEvento(`${semCategoria} circulações sem zona ficaram fora do plano; escolha-lhes uma zona.`, true);
        } catch (erro) {
            if (erro.name === 'AbortError' || pedido !== carregamento) return;
            status.className = 'sim-status error';
            status.textContent = erro.message;
        }
    }

    /** Viagem visada pelo ID do formulário: um carro fora do plano ou uma circulação (de preferência a que está no terminal). */
    function viagemPorId(id) {
        const candidatas = viagens.filter(v => v.ViagemId === id);
        return candidatas.find(v => v.InicioSegundos <= tempo && tempo < v.FimSegundos) ?? candidatas[0] ?? null;
    }

    async function onDespachar(evento) {
        evento.preventDefault();
        const id = el('sim-dispatch-id').value.trim();
        const zona = el('sim-dispatch-zone').value;
        const chegada = lerCampoHora('sim-dispatch-arrival');
        let partida = lerCampoHora('sim-dispatch-departure');
        if (chegada != null && partida != null && partida <= chegada) partida += 86400; // parte no dia seguinte

        const automatica = zona === '*' && esquema().criterio === 'Permanencia';
        if (!id || chegada == null || partida == null || !(automatica || categoria(zona))) {
            mostrarAlertaLotacao('Indique a matrícula, a zona e as horas de chegada e partida (HH:mm:ss).');
            adicionarEvento('Despacho rejeitado por dados inválidos.', true);
            return;
        }
        if (viagens.some(v => v.ForaDoPlano && v.ViagemId === id)) {
            mostrarAlertaLotacao(`Já existe um carro fora do plano com o identificador ${id}.`);
            return;
        }

        const extra = {
            Id: `extra-${id}`, ViagemId: id, Operador: 'Fora do plano', Linha: null, Origem: null, Destino: null,
            InicioSegundos: chegada, FimSegundos: partida, PermanenciaEstimada: false, Categoria: null,
            ForaDoPlano: true, manual: automatica ? {} : { [config.modo]: zona }, caisAtracado: null,
            Chega: true, Parte: true, simulado: null, Previsto: { inicio: chegada, fim: partida }
        };
        viagens.push(extra);
        criarLista();
        adicionarEvento(`[Despacho] ${id} (${rotulo(zonaDe(extra))}) ${hora(chegada)} – ${hora(partida)} acrescentado ao plano.`);

        const plano = await planear();
        if (!plano) return;
        const cais = alocacoes.get(extra.Id);
        if (cais != null) {
            caisSelecionado = cais;
            adicionarEvento(`[Otimização] ${id} atribuído ao cais ${codigo(cais)}.`);
            atualizar();
        } else {
            adicionarEvento(`[Otimização] Sem cais para ${id}: o terminal está cheio nessa janela.`, true);
        }
    }

    function onAtracar() {
        const v = viagemPorId(el('sim-dispatch-id').value.trim());
        const cais = v ? alocacoes.get(v.Id) : null;
        if (!v || cais == null) {
            adicionarEvento('[Operação] Autocarro não encontrado ou sem cais atribuído.', true);
            return;
        }
        v.caisAtracado = cais;
        adicionarEvento(`[Operação] ${v.ViagemId} atracado no cais ${codigo(cais)} (fica fixo ao replanear).`);
        assinaturaPainel = '';
        atualizar();
    }

    async function onPartida() {
        const v = viagemPorId(el('sim-dispatch-id').value.trim());
        if (!v || tempo >= v.FimSegundos) {
            adicionarEvento('[Operação] Autocarro não encontrado ou já partiu.', true);
            return;
        }
        if (tempo < v.InicioSegundos) {
            adicionarEvento(`[Operação] ${v.ViagemId} ainda não chegou (${hora(v.InicioSegundos)}).`, true);
            return;
        }
        v.FimSegundos = Math.max(v.InicioSegundos + 60, Math.floor(tempo));
        // Fora do modo com atrasos a partida passa a ser a do horário; no modo com atrasos fica travada ao replanear.
        if (!v.simulado) v.Previsto.fim = v.FimSegundos;
        v.caisAtracado = null;
        adicionarEvento(`[Operação] ${v.ViagemId} partiu às ${hora(v.FimSegundos)}; cais libertado.`);
        criarLista();
        await planear();
    }

    /** Legenda, seletores de zona e rótulos que dependem do esquema de zonamento em uso. */
    function renderLegenda() {
        const e = esquema();
        const porPermanencia = e.criterio === 'Permanencia';
        const livre = e.criterio === 'Livre';
        const corpo = el('sim-legenda-corpo');
        corpo.replaceChildren();
        let anterior = null;
        for (const c of e.categorias) {
            const linha = document.createElement('tr');
            const nome = document.createElement('th');
            const marca = document.createElement('span');
            marca.className = 'sim-zona';
            marca.style?.setProperty('--cor', c.cor);
            nome.append(marca, texto('span', c.nome));

            let criterio = livre ? 'Todas as circulações · qualquer cais livre, sem zonas (a desempatar, o de menor tempo de circulação)'
                : 'Categoria da circulação ou escolha manual';
            if (porPermanencia) {
                criterio = c.ateMinutos != null ? `Paragens até ${c.ateMinutos} min`
                    : anterior != null ? `Paragens com mais de ${anterior} min` : 'Restantes paragens';
                if (c.ateMinutos != null) anterior = Math.max(anterior ?? 0, c.ateMinutos);
                if (c.preferencia === 'Saida') criterio += ' · junto à saída';
                if (c.preferencia === 'Fundo') criterio += ' · no fundo do canal';
            }

            const reserva = numerosCais.filter(n => e.cais[n] !== c.id && SimulacaoPlaneador.categoriaDe(e, e.cais[n])?.reserva);
            let cheia = reserva.length ? `cais de reserva ${formatarCais(reserva)}` : '—';
            if (e.ultimoRecurso) cheia += reserva.length ? '; depois, qualquer cais livre' : ' qualquer cais livre';
            linha.append(nome, texto('td', formatarCais(caisDe(c.id))), texto('td', criterio), texto('td', cheia.replace(/^— /, '')));
            corpo.append(linha);
        }

        el('sim-legenda-titulo').textContent = `Atribuição de cais ${nomesModo[config.modo]}`;
        el('sim-map-legend').textContent = e.categorias.map(c => `${c.nome} ${formatarCais(caisDe(c.id))}`).join(' · ');

        const preencher = (id, opcoes) => {
            const select = el(id);
            // Na primeira vez fica a primeira opção; depois mantém-se a escolha, se ainda existir.
            const atual = select.dataset.preenchido ? select.value : null;
            select.dataset.preenchido = '1';
            select.replaceChildren(...opcoes.map(([valor, nome]) => opcao(valor, nome)));
            select.value = opcoes.some(([valor]) => valor === atual) ? atual : opcoes[0]?.[0] ?? '';
        };
        const categorias = e.categorias.map(c => [c.id, c.nome]);
        preencher('sim-dispatch-zone', porPermanencia ? [['*', 'Automática (pela permanência)'], ...categorias] : categorias);
        const automatica = porPermanencia ? 'Automática (pela permanência)' : livre ? 'Automática (todas em Livre)' : 'Categoria da circulação';
        preencher('sim-bulk-zone', [['*', automatica], ['', 'Sem zona'], ...categorias]);
    }

    /** Painel de gestão: categorias do esquema em uso e tipologia de cada cais. */
    function renderConfig() {
        const e = esquema();
        const porPermanencia = e.criterio === 'Permanencia';
        // No zonamento livre só se muda o nome e a cor: mais categorias ou tipologias deixariam de ser "livre".
        const livre = e.criterio === 'Livre';
        el('sim-config-add').hidden = livre;
        el('sim-config-ultimo-campo').hidden = livre;
        el('sim-config-cais-bloco').hidden = livre;
        const campo = (rotuloCampo, controlo) => {
            const label = texto('label', rotuloCampo);
            label.append(controlo);
            return label;
        };
        const entrada = (tipo, valor, aoMudar) => {
            const input = document.createElement('input');
            input.type = tipo;
            if (tipo === 'checkbox') input.checked = !!valor; else input.value = valor ?? '';
            input.addEventListener('change', () => { aoMudar(input); aplicarConfig(); });
            return input;
        };

        const lista = el('sim-config-categorias');
        lista.replaceChildren();
        for (const c of e.categorias) {
            const linha = document.createElement('div');
            linha.className = 'sim-config-linha';
            linha.append(
                campo('Cor', entrada('color', c.cor, i => { c.cor = i.value; })),
                campo('Nome', entrada('text', c.nome, i => { c.nome = i.value.trim() || c.nome; })));
            if (porPermanencia) {
                const ate = entrada('number', c.ateMinutos, i => {
                    c.ateMinutos = i.value === '' || !Number.isFinite(Number(i.value)) ? null : Math.max(0, Number(i.value));
                });
                ate.min = '0';
                ate.placeholder = 'sem limite';
                linha.append(campo('Paragens até (min)', ate));
            }
            if (livre) {
                linha.append(texto('span', `Cais: ${formatarCais(caisDe(c.id))}`, 'sim-config-cais-lista'));
                lista.append(linha);
                continue;
            }
            const preferencia = document.createElement('select');
            preferencia.append(opcao('Nenhuma', 'Indiferente'), opcao('Saida', 'Junto à saída'), opcao('Fundo', 'No fundo do canal'));
            preferencia.value = c.preferencia || 'Nenhuma';
            preferencia.addEventListener('change', () => { c.preferencia = preferencia.value; aplicarConfig(); });
            const remover = texto('button', 'Remover');
            remover.type = 'button';
            remover.disabled = e.categorias.length <= 1;
            remover.addEventListener('click', () => {
                e.categorias = e.categorias.filter(outra => outra !== c);
                for (const n of numerosCais) if (e.cais[n] === c.id) delete e.cais[n];
                aplicarConfig();
            });
            linha.append(
                campo('Posição preferida', preferencia),
                campo('Reserva das outras', entrada('checkbox', c.reserva, i => { c.reserva = i.checked; })),
                texto('span', `Cais: ${formatarCais(caisDe(c.id))}`, 'sim-config-cais-lista'),
                remover);
            lista.append(linha);
        }

        const grelha = el('sim-config-cais');
        grelha.replaceChildren();
        for (const n of numerosCais) {
            const select = document.createElement('select');
            select.append(opcao('', 'Sem categoria'), ...e.categorias.map(c => opcao(c.id, c.nome)));
            select.value = categoria(e.cais[n]) ? e.cais[n] : '';
            select.style?.setProperty('border-color', cor(e.cais[n]));
            select.addEventListener('change', () => {
                if (select.value) e.cais[n] = select.value; else delete e.cais[n];
                aplicarConfig();
            });
            grelha.append(campo(codigo(n), select));
        }

        el('sim-config-ultimo').checked = !!e.ultimoRecurso;
        el('sim-config-titulo').textContent = `Gerir categorias e tipologias dos cais · zonamento ${nomesModo[config.modo]}`;
    }

    /** Controlos dos atrasos simulados: só aparecem no modo com atrasos. */
    function renderControlosAtrasos() {
        el('sim-atrasos-controlos').hidden = !modoAtrasos();
        el('sim-atrasos-intensidade').value = config.atrasos.intensidade;
        el('sim-atrasos-entrada').value = String(config.atrasos.entrada);
        el('sim-atrasos-saida').value = String(config.atrasos.saida);
        el('sim-atrasos-embarque').value = String(config.atrasos.embarque);
        if (!modoAtrasos()) el('sim-atrasos-resumo').textContent = '';
        assinaturaPainelPublico = '';
    }

    /** Muda um parâmetro dos atrasos: guarda e volta a planear (as viagens já no terminal ficam como estão). */
    function aplicarAtrasos(alterar) {
        alterar(config.atrasos);
        guardarConfig();
        renderControlosAtrasos();
        if (viagens.length) agendarPlaneamento();
    }

    const inteiroEntre = (valor, maximo) => Math.min(maximo, Math.max(0, Math.round(Number(valor) || 0)));
    el('sim-atrasos-intensidade').addEventListener('change', () =>
        aplicarAtrasos(a => { a.intensidade = el('sim-atrasos-intensidade').value; }));
    el('sim-atrasos-entrada').addEventListener('change', () =>
        aplicarAtrasos(a => { a.entrada = inteiroEntre(el('sim-atrasos-entrada').value, 20); }));
    el('sim-atrasos-saida').addEventListener('change', () =>
        aplicarAtrasos(a => { a.saida = inteiroEntre(el('sim-atrasos-saida').value, 20); }));
    el('sim-atrasos-embarque').addEventListener('change', () =>
        aplicarAtrasos(a => { a.embarque = inteiroEntre(el('sim-atrasos-embarque').value, 60); }));
    el('sim-atrasos-novos').addEventListener('click', () => aplicarAtrasos(a => {
        a.semente = (Number(a.semente) || 1) + 1;
        adicionarEvento(`[Atrasos] Novos atrasos simulados (cenário ${a.semente}).`);
    }));

    /** Depois de alterar o zonamento: guarda, redesenha e volta a planear o dia. */
    function aplicarConfig() {
        guardarConfig();
        renderControlosAtrasos();
        renderConfig();
        renderLegenda();
        criarLista();
        assinaturaPainel = '';
        if (viagens.length) agendarPlaneamento();
        atualizar();
    }

    el('sim-mode').value = config.modo;
    el('sim-mode').addEventListener('change', () => {
        if (!Object.hasOwn(config.esquemas, el('sim-mode').value)) return;
        config.modo = el('sim-mode').value;
        viagens.forEach(v => { v.caisAtracado = null; });
        aplicarConfig();
    });
    el('sim-config-add').addEventListener('click', () => {
        const e = esquema();
        e.categorias.push({
            id: `cat-${Date.now().toString(36)}`, nome: `Nova categoria ${e.categorias.length + 1}`,
            cor: paleta[e.categorias.length % paleta.length], reserva: false, preferencia: 'Nenhuma', ateMinutos: null
        });
        aplicarConfig();
    });
    el('sim-config-ultimo').addEventListener('change', () => { esquema().ultimoRecurso = !!el('sim-config-ultimo').checked; aplicarConfig(); });
    el('sim-config-reset').addEventListener('click', () => {
        config.esquemas[config.modo] = SimulacaoPlaneador.esquemasPorOmissao(ordemSaida)[config.modo];
        viagens.forEach(v => { delete v.manual[config.modo]; });
        aplicarConfig();
    });
    el('sim-total-cais').textContent = `${numerosCais.length} cais operacionais (${formatarCais(numerosCais)}) de ${SimulacaoPlanta.lugares.length} lugares`;
    renderConfig();
    renderControlosAtrasos();
    renderLegenda();

    el('sim-load').addEventListener('click', carregar);
    el('sim-plan').addEventListener('click', () => planear());
    el('sim-cmp-run').addEventListener('click', () => comparar());
    el('sim-date').addEventListener('change', carregar);
    el('sim-dispatch-form').addEventListener('submit', onDespachar);
    el('sim-dispatch-dock').addEventListener('click', onAtracar);
    el('sim-dispatch-leave').addEventListener('click', onPartida);
    el('sim-events-clear').addEventListener('click', () => el('sim-events').replaceChildren());

    canvas.addEventListener('click', evento => {
        const rect = canvas.getBoundingClientRect();
        const x = (evento.clientX - rect.left) * LARGURA_MAPA / rect.width;
        const y = (evento.clientY - rect.top) * ALTURA_MAPA / rect.height;
        const cais = SimulacaoPlanta.encontrarLugar(x, y);
        if (!cais) return;
        if (!cais.ativo) {
            caisSelecionado = null;
            el('sim-inspector').textContent = `${cais.nome}: lugar não operacional, fora da simulação. Pode ativá-lo em Simulação › Cais do terminal.`;
            atualizar();
            return;
        }
        caisSelecionado = cais.id;
        const v = viagens.find(a => alocacoes.get(a.Id) === cais.id && a.InicioSegundos <= tempo && tempo < a.FimSegundos);
        if (v) el('sim-dispatch-id').value = v.ViagemId;
        atualizar();
    });

    el('sim-play').addEventListener('click', () => {
        if (emExecucao) parar();
        else {
            if (tempo >= 86400) tempo = 0;
            emExecucao = true;
            ultimoFrame = null;
            el('sim-play').textContent = 'Pausar';
        }
    });

    el('sim-reset').addEventListener('click', () => { parar(); tempo = 0; atualizar(); });
    el('sim-time').addEventListener('input', e => {
        tempo = Number(e.target.value);
        atualizar();
        definirCampoHora('sim-dispatch-arrival', Math.min(tempo, 86399));
        definirCampoHora('sim-dispatch-departure', Math.min(tempo, 86399) + 20 * 60);
    });

    el('sim-bulk-apply').addEventListener('click', () => {
        const zona = el('sim-bulk-zone').value;
        viagens.forEach(v => {
            if (v.ForaDoPlano) return;
            if (zona === '*') delete v.manual[config.modo];
            else v.manual[config.modo] = zona;
            v.caisAtracado = null;
        });
        criarLista();
        planear();
    });

    carregar();
    requestAnimationFrame(frame);
})();
