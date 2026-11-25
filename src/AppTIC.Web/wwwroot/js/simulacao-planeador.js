'use strict';

const SimulacaoPlaneador = (() => {
    const T = globalThis.TERMINAL;
    if (!T) throw new Error('Falta a configuração do terminal (TERMINAL).');
    /** Cais operacionais (configurados no backoffice): 1–8 são C1–C8 (embarque) e 9–38 são P1–P30 (estacionamento). */
    const CAIS = T.Lugares.filter(l => l.Operacional).map(l => l.Numero);
    const TOTAL_CAIS = CAIS.length;
    const embarque = T.Lugares.filter(l => l.Operacional && !l.MarchaAtras).map(l => l.Numero);
    const estacionamento = T.Lugares.filter(l => l.Operacional && l.MarchaAtras).map(l => l.Numero);
    /** Zonas por região: Lisboa C1–C4, Internacional C5–C8, Norte os dois primeiros lugares P e Comum os restantes. */
    const caisComuns = estacionamento.slice(2);
    const zonas = {
        Lisboa: embarque.filter(n => n <= 4), Internacional: embarque.filter(n => n > 4),
        Norte: estacionamento.slice(0, 2), Comum: caisComuns
    };
    /** Cais do mais próximo ao mais distante da saída (distância cais → saída da matriz de tempos; igual ao servidor). */
    const ORDEM_SAIDA = [...T.OrdemSaida];

    /**
     * Esquemas de zonamento por omissão. Cada esquema tem as categorias (tipologias) e a categoria de cada cais.
     * - Livre: sem zonas; qualquer autocarro pode usar qualquer cais livre.
     * - Regiao: a categoria vem da circulação (Lisboa, Internacional, Norte, Comum).
     * - Permanencia: a categoria vem do tempo de paragem; as paragens rápidas ficam junto à saída e as
     *   esperas longas no fundo do canal, para não bloquearem a via com manobras.
     */
    function esquemasPorOmissao(ordemSaida = ORDEM_SAIDA) {
        const cais = {};
        for (const [zona, lista] of Object.entries(zonas)) for (const id of lista) cais[id] = zona;
        const porPermanencia = {};
        // Cerca de um terço dos cais para cada categoria (6 + 5 + 6 com 17 cais), a partir da saída.
        const rapidos = Math.round(ordemSaida.length * 6 / 17), intermedios = Math.round(ordemSaida.length * 11 / 17);
        ordemSaida.forEach((id, i) => { porPermanencia[id] = i < rapidos ? 'Rapida' : i < intermedios ? 'Intermedia' : 'Espera'; });
        return {
            Livre: esquemaLivre(),
            Regiao: {
                criterio: 'Categoria',
                ultimoRecurso: false,
                categorias: [
                    { id: 'Lisboa', nome: 'Lisboa', cor: '#3b82f6', reserva: false, preferencia: 'Nenhuma', ateMinutos: null },
                    { id: 'Internacional', nome: 'Internacional', cor: '#f59e0b', reserva: false, preferencia: 'Nenhuma', ateMinutos: null },
                    { id: 'Norte', nome: 'Norte de Portugal', cor: '#a855f7', reserva: false, preferencia: 'Nenhuma', ateMinutos: null },
                    { id: 'Comum', nome: 'Comum', cor: '#10b981', reserva: true, preferencia: 'Nenhuma', ateMinutos: null }
                ],
                cais
            },
            Permanencia: {
                criterio: 'Permanencia',
                ultimoRecurso: true,
                categorias: [
                    { id: 'Rapida', nome: 'Rápida (largada)', cor: '#22c55e', reserva: false, preferencia: 'Saida', ateMinutos: 5 },
                    { id: 'Intermedia', nome: 'Intermédia', cor: '#eab308', reserva: true, preferencia: 'Nenhuma', ateMinutos: 10 },
                    { id: 'Espera', nome: 'Espera (tomada)', cor: '#ef4444', reserva: false, preferencia: 'Fundo', ateMinutos: null }
                ],
                cais: porPermanencia
            },
            // Zonas por tempo de permanência (curta, média, longa) com atrasos simulados: as horas também são otimizadas.
            Atrasos: {
                criterio: 'Permanencia',
                ultimoRecurso: true,
                categorias: [
                    { id: 'Curta', nome: 'Curta', cor: '#22c55e', reserva: false, preferencia: 'Saida', ateMinutos: 5 },
                    { id: 'Media', nome: 'Média', cor: '#eab308', reserva: true, preferencia: 'Nenhuma', ateMinutos: 15 },
                    { id: 'Longa', nome: 'Longa', cor: '#ef4444', reserva: false, preferencia: 'Fundo', ateMinutos: null }
                ],
                cais: Object.fromEntries(Object.entries(porPermanencia)
                    .map(([id, c]) => [id, { Rapida: 'Curta', Intermedia: 'Media', Espera: 'Longa' }[c]]))
            }
        };
    }

    /** Intensidade dos atrasos simulados: probabilidade de atraso e atraso máximo (min). */
    const INTENSIDADES = {
        baixa: { probabilidade: 0.15, maximo: 10, nome: 'Baixa' },
        media: { probabilidade: 0.35, maximo: 20, nome: 'Média' },
        alta: { probabilidade: 0.6, maximo: 40, nome: 'Alta' }
    };

    /** Número pseudo-aleatório em [0, 1) estável para o mesmo texto (o mesmo autocarro e semente dão o mesmo atraso). */
    function aleatorio(texto) {
        let h = 2166136261;
        for (let i = 0; i < texto.length; i++) h = Math.imul(h ^ texto.charCodeAt(i), 16777619);
        h += 0x6d2b79f5;
        let t = h;
        t = Math.imul(t ^ (t >>> 15), t | 1);
        t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
        return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
    }

    /**
     * Atraso simulado à chegada (min) de cada viagem: a maioria chega à hora; as atrasadas têm atrasos pequenos
     * mais vezes do que grandes; algumas chegam 1–3 min adiantadas. Os carros fora do plano chegam à hora.
     */
    function gerarAtrasos(viagens, intensidade = 'media', semente = 1) {
        const p = INTENSIDADES[intensidade] ?? INTENSIDADES.media;
        const atrasos = new Map();
        for (const v of viagens) {
            if (v.ForaDoPlano) { atrasos.set(v.Id, 0); continue; }
            const u = aleatorio(`${semente}|${v.Id}|a`);
            const magnitude = aleatorio(`${semente}|${v.Id}|m`);
            if (u < p.probabilidade) atrasos.set(v.Id, 1 + Math.floor(magnitude * magnitude * p.maximo));
            else if (u > 0.93) atrasos.set(v.Id, -1 - Math.floor(magnitude * 3));
            else atrasos.set(v.Id, 0);
        }
        return atrasos;
    }

    /** Corpo do pedido de planeamento com atrasos (OR-Tools: horas e cais); entrada/saída em veículos por minuto (0 = sem limite). */
    function pedidoAtrasos(esquema, autocarros, ordemSaida = ORDEM_SAIDA, entrada = 3, saida = 3) {
        const base = pedido(esquema, autocarros, ordemSaida);
        return { ...base, CapacidadeEntradaPorMinuto: entrada, CapacidadeSaidaPorMinuto: saida };
    }

    /** Zonamento livre (modo da simulação e referência da comparação): uma só categoria com todos os cais e sem posição preferida. */
    function esquemaLivre() {
        const cais = {};
        for (const n of CAIS) cais[n] = 'Livre';
        return {
            criterio: 'Livre',
            ultimoRecurso: false,
            categorias: [{ id: 'Livre', nome: 'Livre', cor: '#94a3b8', reserva: false, preferencia: 'Nenhuma', ateMinutos: null }],
            cais
        };
    }

    const categoriaDe = (esquema, id) => esquema.categorias.find(c => c.id === id) ?? null;

    function caisDaCategoria(esquema, id) {
        return CAIS.filter(n => esquema.cais[n] === id);
    }

    /** Cais que uma categoria pode usar, por nível: os seus, os de reserva e, em último recurso, os restantes. */
    function opcoes(esquema, id, ordemSaida = ORDEM_SAIDA) {
        const categoria = categoriaDe(esquema, id);
        if (!categoria) return { primarios: [], reserva: [], outros: [] };
        const posicao = n => ordemSaida.indexOf(n);
        const ordenar = lista => categoria.preferencia === 'Saida' ? lista.sort((a, b) => posicao(a) - posicao(b))
            : categoria.preferencia === 'Fundo' ? lista.sort((a, b) => posicao(b) - posicao(a)) : lista;
        const todos = [...CAIS];
        const deReserva = n => categoriaDe(esquema, esquema.cais[n])?.reserva === true;
        return {
            primarios: ordenar(todos.filter(n => esquema.cais[n] === id)),
            reserva: ordenar(todos.filter(n => esquema.cais[n] !== id && deReserva(n))),
            outros: esquema.ultimoRecurso ? ordenar(todos.filter(n => esquema.cais[n] !== id && !deReserva(n))) : []
        };
    }

    /** Categoria pelo tempo de paragem: a de menor limite que o cobre; sem limite fica com as mais longas. */
    function categoriaPorPermanencia(esquema, minutos) {
        const comLimite = esquema.categorias.filter(c => c.ateMinutos != null).sort((a, b) => a.ateMinutos - b.ateMinutos);
        return (comLimite.find(c => minutos <= c.ateMinutos) ?? esquema.categorias.find(c => c.ateMinutos == null))?.id ?? '';
    }

    /** Corpo do pedido de planeamento ao servidor (OR-Tools). */
    function pedido(esquema, autocarros, ordemSaida = ORDEM_SAIDA) {
        return {
            Categorias: esquema.categorias.map(c => ({
                Id: c.id, Cais: caisDaCategoria(esquema, c.id), Reserva: !!c.reserva, Preferencia: c.preferencia || 'Nenhuma'
            })),
            UltimoRecurso: !!esquema.ultimoRecurso,
            OrdemSaida: ordemSaida,
            Autocarros: autocarros
        };
    }

    /** Regra do primeiro cais livre (plano provisório quando o servidor não responde). A zona vem de `v.zona`. */
    function alocar(viagens, esquema = esquemasPorOmissao().Regiao, ordemSaida = ORDEM_SAIDA) {
        const existe = v => categoriaDe(esquema, v.zona) !== null;
        const eventos = [];
        for (const v of viagens) {
            if (!existe(v) || v.FimSegundos <= v.InicioSegundos) continue;
            eventos.push({ tempo: v.InicioSegundos, fim: false, viagem: v });
            eventos.push({ tempo: v.FimSegundos, fim: true, viagem: v });
        }
        eventos.sort((a, b) => a.tempo - b.tempo || Number(b.fim) - Number(a.fim) || a.viagem.Id.localeCompare(b.viagem.Id));
        const ocupados = new Set();
        const alocacoes = new Map();
        const permitidos = new Map();
        for (const evento of eventos) {
            const v = evento.viagem;
            if (evento.fim) {
                const cais = alocacoes.get(v.Id);
                if (cais != null) ocupados.delete(cais);
            } else {
                if (!permitidos.has(v.zona)) {
                    const o = opcoes(esquema, v.zona, ordemSaida);
                    permitidos.set(v.zona, [...o.primarios, ...o.reserva, ...o.outros]);
                }
                const cais = permitidos.get(v.zona).find(id => !ocupados.has(id)) ?? null;
                alocacoes.set(v.Id, cais);
                if (cais != null) ocupados.add(cais);
            }
        }
        return alocacoes;
    }

    return {
        zonas, caisComuns, CAIS, TOTAL_CAIS, ORDEM_SAIDA,
        esquemasPorOmissao, esquemaLivre, categoriaDe, caisDaCategoria, opcoes, categoriaPorPermanencia, pedido, alocar,
        INTENSIDADES, gerarAtrasos, pedidoAtrasos
    };
})();

if (typeof module !== 'undefined') module.exports = SimulacaoPlaneador;
