'use strict';
/* Visuels de jeux : boîtes en 3D, étagères, scène de l'accueil, présentoir du Store, galerie, couleur d'ambiance. */
const calm = matchMedia('(prefers-reduced-motion: reduce)');
/** Largeurs demandées au serveur, par sorte d'image. Vide : les fichiers d'origine. */
const artWidths = {};
const widthOf = (kind) => (artWidths[kind] ? '?w=' + artWidths[kind] : '');
const artUrl = (g, name) => `/api/games/${g.id}/art/${name}${widthOf(name.replace(/-\d+$/, ''))}`;
const coverUrl = (g) => `/api/games/${g.id}/cover${widthOf('cover')}`;

const backdropUrl = (g) =>
{
    if (g.hasBackdrop)
    {
        return artUrl(g, 'background');
    }

    if (g.shots)
    {
        return artUrl(g, 'shot-0');
    }

    return g.hasCover ? coverUrl(g) : '';
};

const isWide = (g) => g.hasBackdrop || g.shots > 0;

const arrow = (way, label, onclick) =>
    el(
        'button',
        { type: 'button', className: 'arrow ' + (way < 0 ? 'prev' : 'next'), ariaLabel: label, onclick },
        el('span'),
    );

// ---------- couleur d'ambiance ----------
const hues = new Map();

/** Teinte et vivacité OKLCH d'une couleur sRGB (0 à 255). */
function oklch(r, g, b)
{
    const [x, y, z] = [r, g, b].map((v) =>
        (v /= 255) <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4,
    );

    const l = Math.cbrt(0.4122 * x + 0.5363 * y + 0.0515 * z);
    const m = Math.cbrt(0.2119 * x + 0.6807 * y + 0.1074 * z);
    const s = Math.cbrt(0.0883 * x + 0.2817 * y + 0.63 * z);

    const A = 1.978 * l - 2.4286 * m + 0.4506 * s;
    const B = 0.0259 * l + 0.7828 * m - 0.8087 * s;

    return [((Math.atan2(B, A) * 180) / Math.PI + 360) % 360, Math.hypot(A, B)];
}

/** Couleur dominante d'une jaquette : la famille de teintes la plus présente, les gris étant ignorés. */
function hueOf(url)
{
    if (!hues.has(url))
    {
        hues.set(
            url,
            (async () =>
            {
                const img = new Image();
                img.src = url;
                await img.decode();

                const c = el('canvas', { width: 28, height: 28 });
                const x = c.getContext('2d', { willReadFrequently: true });

                x.drawImage(img, 0, 0, 28, 28);

                const px = x.getImageData(0, 0, 28, 28).data;
                const bins = new Float64Array(18);

                for (let i = 0; i < px.length; i += 4)
                {
                    const [h, k] = oklch(px[i], px[i + 1], px[i + 2]);

                    if (k > 0.04)
                    {
                        bins[Math.floor(h / 20) % 18] += k;
                    }
                }

                const score = bins.map((v, i) => v + 0.6 * (bins[(i + 1) % 18] + bins[(i + 17) % 18]));
                const top = score.indexOf(Math.max(...score));

                return [top * 20 + 10, Math.min(1.15, 0.35 + score[top] / 28)];
            })().catch(() => null),
        );
    }

    return hues.get(url);
}

let hueNow = 340;
let hueAsked = 0;

/** Teinte toute l'interface : couleur d'un jeu, ou du profil quand aucun jeu n'est mis en avant. */
async function ambiance(g)
{
    const ask = ++hueAsked;
    const hex = (typeof me === 'object' && !me.guest && me.color) || '#a3216b';

    const [h, vif] = (g?.hasCover && (await hueOf(coverUrl(g)))) || [
        oklch(...[1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16)))[0],
        1,
    ];

    if (ask !== hueAsked)
    {
        return;
    }

    hueNow += ((((h - hueNow) % 360) + 540) % 360) - 180; // par le plus court chemin

    for (const e of [document.body, $('fond')])
    {
        e.style.setProperty('--hue', hueNow);
        e.style.setProperty('--vif', vif);
    }
}

// ---------- boîtes ----------
/** Boîtier d'une console : classe, teinte et hauteur en millimètres (190 par défaut). */
const CASES = [
    [/switch 2/i, 'switch', 12, 170],
    [/switch/i, 'switch', 25, 170],
    [/3ds/i, 'n3ds', 40, 123],
    [/nintendo ds|\bds\b/i, 'ds', 230, 123],
    [/psp/i, 'psp', 200, 176],
    [/vita/i, 'vita', 250, 135],
    [/playstation [345]|ps[345]/i, 'bluray', 260, 170],
    [/playstation 2|ps2/i, 'ps2', 268],
    [/playstation/i, 'ps1', 310, 128],
    [/wii/i, 'wii', 210],
    [/xbox/i, 'xbox', 145],
];

const caseOf = (platform) => CASES.find((c) => c[0].test(platform || '')) || [, '', 340];

const picture = (src, lazy = true) =>
    el('img', { ...(lazy && { loading: 'lazy' }), src, alt: '', draggable: false, decoding: 'async' });

/** Boîte en relief : jaquette, vraie tranche si elle est connue, sinon tranche au titre du jeu. full ajoute le dos. */
function box(g, title, full = false)
{
    const name = g?.title || title || '';
    const kind = caseOf(g?.platform)[1];

    const front = el(
        'span',
        { className: 'avant' },
        g?.hasCover
            ? picture(coverUrl(g), !full)
            : el(
                'span',
                { className: 'sans' },
                el('span', { textContent: name }),
                g && el('small', { textContent: g.platform }),
            ),
    );

    const b = el(
        'span',
        { className: 'boite ' + kind },
        el('span', { className: 'ombre' }),
        el(
            'span',
            { className: 'solide' },
            front,
            el(
                'span',
                { className: 'tranche' },
                g?.hasSpine ? picture(artUrl(g, 'spine'), !full) : el('b', { textContent: name }),
            ),
            el('span', { className: 'cote' }),
            full && [
                el(
                    'span',
                    { className: 'dos' },
                    g?.hasBack
                        ? picture(artUrl(g, 'back'), false)
                        : el('span', { className: 'sans' }, el('span', { textContent: name })),
                ),
                el('span', { className: 'dessus' }),
                el('span', { className: 'dessous' }),
            ],
        ),
    );

    b.ariaHidden = 'true';
    // Faute de jaquette, LaunchBox fournit parfois un logo ou une capture : on ne l'étire pas.
    const img = front.querySelector('img');

    img?.addEventListener(
        'load',
        () =>
        {
            const s = getComputedStyle(b);
            const want = s.getPropertyValue('--cw') / s.getPropertyValue('--ch');
            const ratio = img.naturalWidth / img.naturalHeight;

            if (want && Math.abs(ratio / want - 1) > 0.16)
            {
                b.classList.add('odd');
                const f = picture(img.src);
                f.className = 'flou';
                front.prepend(f);
            }
        },
        { once: true },
    );

    return b;
}

/** Boîte de décor, sans jeu. */
const decor = (motif, kind = '') =>
    el(
        'span',
        { className: 'boite ' + kind },
        el(
            'span',
            { className: 'solide' },
            el('span', { className: 'avant' }, el('span', { className: 'motif ' + motif })),
            el('span', { className: 'tranche' }, el('b', { textContent: 'RaxoShare' })),
            el('span', { className: 'cote' }),
        ),
    );

/** Sous la souris, la boîte se tourne vers le pointeur et son reflet glisse. */
let tilted;

function tilt(b, e, zone)
{
    const r = zone.getBoundingClientRect();
    const x = (e.clientX - r.left) / r.width;
    const y = (e.clientY - r.top) / r.height;

    b.style.setProperty('--ry', `${(x - 0.5) * 50}deg`);
    b.style.setProperty('--rx', `${(0.5 - y) * 22}deg`);
    b.style.setProperty('--mx', `${100 - x * 100}%`);
}

function untilt(b)
{
    for (const p of ['--ry', '--rx', '--mx'])
    {
        b?.style.removeProperty(p);
    }

    b?.classList.remove('suivi');
}

document.addEventListener(
    'pointermove',
    (e) =>
    {
        if (e.pointerType !== 'mouse' || calm.matches)
        {
            return;
        }

        const zone = e.target.closest?.('a.game, a.wide, .vedette, .card.now, a.partie');
        const b = zone?.querySelector('.boite');

        if (b !== tilted)
        {
            untilt(tilted);
            tilted = b;
            b?.classList.add('suivi');
        }

        if (b)
        {
            tilt(b, e, zone);
        }
    },
    { passive: true },
);

/** Grande boîte de la fiche : on la fait tourner au doigt, à la souris ou au clavier. */
function turntable(g)
{
    const b = box(g, '', true);

    let angle = 28;
    let tip = 0;
    let from = null;

    const set = () =>
    {
        b.style.setProperty('--ry', angle + 'deg');
        b.style.setProperty('--rx', tip + 'deg');
        b.style.setProperty('--mx', `${50 + Math.sin((angle * Math.PI) / 180) * 50}%`);
        label();
    };

    const seen = () => Math.cos((angle * Math.PI) / 180) < 0;

    const flip = el('button', {
        type: 'button',
        className: 'btn',
        onclick: () =>
        {
            if (seen())
            {
                angle = Math.round((angle - 180) / 360) * 360 + 388;
            }
            else
            {
                angle = Math.round(angle / 360) * 360 + 208;
            }

            tip = 0;
            set();
        },
    });

    const label = () => (flip.textContent = seen() ? "Voir l'avant" : 'Voir le dos');

    b.addEventListener('pointerdown', (e) =>
    {
        from = [e.clientX, e.clientY, angle, tip];
        b.setPointerCapture(e.pointerId);
        b.classList.add('tenue');
    });

    b.addEventListener('pointermove', (e) =>
    {
        if (from)
        {
            angle = from[2] + (e.clientX - from[0]) * 0.55;
            tip = Math.max(-28, Math.min(28, from[3] - (e.clientY - from[1]) * 0.25));
            set();
        }
    });

    const drop = () =>
    {
        from = null;
        tip = 0;
        b.classList.remove('tenue');
        set();
    };

    b.addEventListener('pointerup', drop);
    b.addEventListener('pointercancel', drop);

    if (calm.matches)
    {
        set();
    }
    else
    {
        angle = -150;
        set();

        setTimeout(() =>
        {
            angle = 28;
            set();
        }, 120);
    }

    return el('div', { className: 'tourne' }, b, flip);
}

/** Fond d'un jeu ; une simple jaquette est floutée, car elle n'a pas le bon format. */
function backdrop(g, lazy = true)
{
    const url = backdropUrl(g);
    const bg = el('div', { className: 'bg' + (isWide(g) ? '' : ' soft') });

    if (url)
    {
        bg.append(picture(url, lazy));
    }

    return bg;
}

const heading = (tag, g) =>
    el(
        tag,
        { className: 'game-title' },
        g.hasLogo ? el('img', { src: artUrl(g, 'logo'), alt: g.title }) : g.title,
    );

const facts = (g) =>
    [g.hasLogo && g.title, g.platform, g.year, g.genre?.split(';')[0].trim()].filter(Boolean).join(', ');

/** L'étagère prend la hauteur de sa plus grande boîte. */
function fit(area)
{
    const list = [...area.children].map((t) => +t.dataset?.haut).filter(Boolean);

    if (list.length)
    {
        area.style.setProperty('--haut', Math.max(...list));
    }

    return area;
}

function tile(g, note)
{
    const [text, on] = note ? [note, false] : status(g);
    const small = el('small', { textContent: text, className: on ? 'on' : '' });

    if (!note)
    {
        small.dataset.game = g.id;
    }

    const t = el(
        'a',
        { className: 'game', href: '#/game/' + g.id },
        el('span', { className: 'rayon' }, box(g)),
        el('strong', { textContent: g.title }),
        small,
    );

    t.dataset.haut = caseOf(g.platform)[3] || 190;
    return t;
}

/** Carte large : la boîte devant le décor du jeu. */
function wide(g, note)
{
    return el(
        'a',
        { className: 'wide', href: '#/game/' + g.id, ariaLabel: g.title },
        backdrop(g),
        box(g),
        el('div', { className: 'txt' }, heading('strong', g), note && el('small', { textContent: note })),
    );
}

/** Carte d'une console : trois de ses boîtes en éventail. */
function consoleCard(platform, list, onclick)
{
    const three = [...list.filter((g) => g.hasCover), ...list].slice(0, 3);

    const c = el(
        'button',
        { type: 'button', className: 'wide console', onclick },
        el(
            'div',
            { className: 'txt' },
            el('strong', { textContent: platform }),
            el('small', { textContent: plural(list.length, 'jeu', 'jeux') }),
        ),
        el(
            'div',
            { className: 'eventail' },
            three.map((g) => box(g)),
        ),
    );

    c.style.setProperty('--teinte', caseOf(platform)[2]);
    return c;
}

/** Rangée qui défile horizontalement ; les flèches n'apparaissent que s'il reste quelque chose de leur côté. */
function shelf(title, tiles, all, kind = '')
{
    const row = fit(el('div', { className: 'row ' + kind }, tiles));

    const move = (way) => () =>
        row.scrollBy({ left: way * row.clientWidth * 0.8, behavior: calm.matches ? 'auto' : 'smooth' });

    const prev = arrow(-1, 'Éléments précédents', move(-1));
    const next = arrow(1, 'Éléments suivants', move(1));

    const update = () =>
    {
        if (!row.scrollLeft)
        {
            row.classList.remove('courte');
            row.classList.toggle('courte', row.scrollWidth <= row.clientWidth + 1);
        }

        prev.hidden = row.scrollLeft < 8;

        next.hidden =
            row.classList.contains('courte') || row.scrollLeft + row.clientWidth > row.scrollWidth - 8;
    };

    row.addEventListener('scroll', update, { passive: true });
    new ResizeObserver(update).observe(row);
    return el(
        'section',
        { className: 'shelf' },
        (title || all) && el('header', {}, el('h2', { textContent: title }), all),
        el('div', { className: 'rail' }, row, prev, next),
    );
}

/** Glissement du doigt vers la gauche ou la droite. */
function onSwipe(area, go)
{
    let x = null;

    area.addEventListener('pointerdown', (e) =>
    {
        x = e.pointerType === 'mouse' ? null : e.clientX;
    });

    area.addEventListener('pointerup', (e) =>
    {
        if (x !== null && Math.abs(e.clientX - x) > 45)
        {
            go(e.clientX < x ? 1 : -1);
        }

        x = null;
    });

    area.addEventListener('pointercancel', () =>
    {
        x = null;
    });
}

let stageGame = '';
let stagePaused = calm.matches;

/** Grand carrousel de l'accueil. La barre de la vignette active mesure le temps restant ; sa fin passe au jeu suivant. */
function stage(hello, slides)
{
    let at = Math.max(
        0,
        slides.findIndex((s) => s.g.id === stageGame),
    );

    const views = slides.map(({ g, kick, actions }) =>
        el(
            'div',
            { className: 'slide' },
            el(
                'a',
                { className: 'vedette', href: '#/game/' + g.id, ariaLabel: g.title, draggable: false },
                box(g),
            ),
            el(
                'div',
                { className: 'info' },
                el('div', { className: 'kick', textContent: kick }),
                heading('h2', g),
                el('p', { className: 'facts', textContent: facts(g) }),
                g.notes && el('p', { className: 'notes', textContent: g.notes }),
                el('div', { className: 'actions' }, actions),
            ),
        ),
    );

    const thumbs = slides.map(({ g }, i) =>
        el(
            'button',
            { type: 'button', className: 'thumb', ariaLabel: g.title, onclick: () => show(i) },
            box(g),
            el('i', { onanimationend: () => show(at + 1) }),
        ),
    );

    const pause = el('button', {
        type: 'button',
        className: 'pause',
        onclick: () =>
        {
            stagePaused = !stagePaused;
            sync();
        },
    });

    const area = el(
        'section',
        { className: 'stage', ariaLabel: 'À la une' },
        views,
        el('h1', { textContent: hello }),
        slides.length > 1 && el('div', { className: 'thumbs' }, thumbs, pause),
    );

    area.setAttribute('aria-roledescription', 'carrousel');

    function sync()
    {
        area.classList.toggle('paused', stagePaused);
        pause.ariaLabel = stagePaused ? 'Reprendre le défilement' : 'Arrêter le défilement';
    }

    /** Les fonds sont lourds : seuls celui affiché et le suivant sont chargés. */
    const load = (i) =>
    {
        const v = views[i];

        if (!v.querySelector('.bg'))
        {
            v.prepend(backdrop(slides[i].g, false));
        }
    };

    function show(i)
    {
        at = (i + slides.length) % slides.length;
        stageGame = slides[at].g.id;
        load(at);
        load((at + 1) % slides.length);

        views.forEach((v, k) =>
        {
            v.classList.toggle('now', k === at);
            v.inert = k !== at;
        });

        thumbs.forEach((t, k) => t.setAttribute('aria-current', String(k === at)));
        ambiance(slides[at].g);
    }

    area.addEventListener('keydown', (e) =>
    {
        if (e.key === 'ArrowRight' || e.key === 'ArrowLeft')
        {
            show(at + (e.key === 'ArrowRight' ? 1 : -1));
            thumbs[at]?.focus();
        }
    });

    onSwipe(area, (way) => show(at + way));
    show(at);
    sync();
    return area;
}

let deckGame = '';

/** Présentoir en relief du Store : la boîte du centre s'ouvre, les autres viennent au centre. */
function deck(games, note)
{
    const n = games.length;

    let at = Math.max(
        0,
        games.findIndex((g) => g.id === deckGame),
    );

    const glow = el('div', { className: 'glow' });
    const info = el('div', { className: 'deck-info', ariaLive: 'polite' });

    const cards = games.map((g, i) =>
        el(
            'a',
            {
                className: 'card',
                href: '#/game/' + g.id,
                ariaLabel: g.title,
                draggable: false,
                onclick: (e) =>
                {
                    if (i !== at)
                    {
                        e.preventDefault();
                        e.stopPropagation();
                        show(i);
                    }
                },
            },
            box(g),
        ),
    );

    function show(i)
    {
        at = (i + n) % n;
        const g = games[at];
        deckGame = g.id;
        untilt(tilted);

        cards.forEach((c, k) =>
        {
            let d = (k - at + n) % n;

            if (d > n / 2)
            {
                d -= n;
            }

            c.style.setProperty('--d1', d);
            c.style.setProperty('--s', Math.sign(d));
            c.style.setProperty('--a', Math.abs(d));
            c.style.zIndex = 20 - Math.abs(d);
            c.classList.toggle('far', Math.abs(d) > 3);
            c.classList.toggle('now', !d);
            c.tabIndex = d ? -1 : 0;
            c.ariaHidden = String(!!d);
        });

        info.replaceChildren(
            el('strong', { textContent: g.title }),
            el('span', { textContent: [g.platform, note(g)].filter(Boolean).join(', ') }),
        );

        const old = [...glow.children];
        glow.append(backdrop(g, false));
        setTimeout(() => old.forEach((x) => x.remove()), 1000);
        ambiance(g);
    }

    const area = el(
        'section',
        { className: 'deck', ariaLabel: 'Présentoir' },
        glow,
        el('div', { className: 'cards' }, cards),
        arrow(-1, 'Jeu précédent', () => show(at - 1)),
        arrow(1, 'Jeu suivant', () => show(at + 1)),
        info,
    );

    area.addEventListener('keydown', (e) =>
    {
        if (e.key === 'ArrowRight' || e.key === 'ArrowLeft')
        {
            e.preventDefault();
            show(at + (e.key === 'ArrowRight' ? 1 : -1));
            cards[at].focus();
        }
    });

    onSwipe(area, (way) => show(at + way));
    show(at);
    return area;
}

/** Historique en journal : une partie par carte, regroupées par jour. */
function journal(history)
{
    const days = new Map();

    for (const h of history)
    {
        const d = dayName(h.start);
        days.set(d, [...(days.get(d) || []), h]);
    }

    return el(
        'div',
        { className: 'journal' },
        [...days].map(([day, list]) =>
            el(
                'section',
                { className: 'jour' },
                el(
                    'header',
                    {},
                    el('h3', { textContent: day }),
                    el('small', { textContent: `${time(list.reduce((s, h) => s + h.seconds, 0))} de jeu` }),
                ),
                el(
                    'ul',
                    { className: 'parties' },
                    list.map((h) =>
                    {
                        const g = gameById(h.gameId);

                        const hour = new Date(h.start).toLocaleTimeString('fr-FR', {
                            hour: '2-digit',
                            minute: '2-digit',
                        });

                        const kids = [
                            box(g, h.title),
                            el(
                                'div',
                                {},
                                el('strong', { textContent: h.title }),
                                el('small', { textContent: `Lancé à ${hour}` }),
                            ),
                            el('span', {
                                className: 'duree',
                                textContent: h.seconds < 60 ? '< 1 min' : time(h.seconds),
                            }),
                        ];

                        return el(
                            'li',
                            {},
                            g
                                ? el('a', { className: 'partie', href: '#/game/' + g.id }, kids)
                                : el('div', { className: 'partie' }, kids),
                        );
                    }),
                ),
            ),
        ),
    );
}

/** Images en grand, avec passage de l'une à l'autre. */
function lightbox(list, at = 0)
{
    const img = el('img');
    const count = el('small');
    const sheet = $('sheet');

    const show = (i) =>
    {
        at = (i + list.length) % list.length;
        img.src = list[at].src;
        img.alt = list[at].alt;
        count.textContent = list.length > 1 ? `${at + 1} sur ${list.length}` : '';
    };

    const go = (way) => (e) =>
    {
        e.stopPropagation();
        show(at + way);
    };

    sheet.className = 'big';
    sheet.ariaLabel = 'Image en grand';

    sheet.replaceChildren(
        img,
        ...(list.length > 1
            ? [arrow(-1, 'Image précédente', go(-1)), arrow(1, 'Image suivante', go(1)), count]
            : []),
    );

    sheet.onkeydown = (e) =>
    {
        if (sheet.className === 'big' && (e.key === 'ArrowRight' || e.key === 'ArrowLeft'))
        {
            show(at + (e.key === 'ArrowRight' ? 1 : -1));
        }
    };

    show(at);
    sheet.showModal();
}

function gallery(g)
{
    const list = Array.from({ length: g.shots }, (_, i) => ({
        src: artUrl(g, 'shot-' + i),
        alt: `${g.title}, image ${i + 1}`,
    }));

    return shelf(
        'Images',
        list.map((x, i) =>
            el(
                'button',
                {
                    type: 'button',
                    className: 'still',
                    ariaLabel: `Agrandir l'image ${i + 1}`,
                    onclick: () => lightbox(list, i),
                },
                el('img', { src: x.src, alt: '', loading: 'lazy' }),
            ),
        ),
        null,
        'stills',
    );
}

/** Les sections montent en place quand elles entrent à l'écran. */
const watcher = new IntersectionObserver(
    (list) =>
        list.forEach((x) =>
        {
            if (x.isIntersecting)
            {
                x.target.classList.add('vu');
                watcher.unobserve(x.target);
            }
        }),
    { rootMargin: '0px 0px -6% 0px' },
);

function reveal(page)
{
    if (calm.matches)
    {
        return;
    }

    // Le premier écran suit déjà la transition de page.
    page.querySelectorAll(
        ':scope > section:not(.stage), :scope > div:not(.scene, .fiche, .vitrines), .vitrines > section:not(.deck), .jour',
    ).forEach((s) =>
    {
        if (s.getBoundingClientRect().top > innerHeight * 0.9)
        {
            s.classList.add('reveal');
            watcher.observe(s);
        }
    });
}

/** La boîte choisie se déplace jusqu'à la fiche du jeu, si le navigateur sait animer un changement de page. */
document.addEventListener('click', (e) =>
{
    const link = e.target.closest?.('a[href^="#/game/"]');
    const pic = link?.querySelector('.boite');

    if (!pic)
    {
        return;
    }

    document.querySelectorAll('.boite').forEach((b) => (b.style.viewTransitionName = ''));
    pic.style.viewTransitionName = 'cover';
});

async function changePage(swap, animate)
{
    if (!animate || calm.matches || !document.startViewTransition)
    {
        return swap();
    }

    const t = document.startViewTransition(swap);

    t.ready.catch(() =>
    {});

    t.finished.catch(() =>
    {});

    await t.updateCallbackDone;
}
