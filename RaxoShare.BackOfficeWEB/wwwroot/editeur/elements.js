'use strict';

/* Éléments libres de « À la une » et « Bannière » : dessin, glisser, redimensionnement, saisie et réglages. Mêmes règles que ConstructeurElements.cs dans le launcher. */
const PARTS = {
    text: ['Texte', 'M5 6h14M12 6v13M9 19h6'],
    button: ['Bouton', 'M4 8.4h16v7.2H4zM8 12h8'],
    image: ['Image', 'M4 5.4h16v13.2H4zM4 16l4.6-4.6 3.6 3.6 2.4-2.4L20 18M15.4 9.4h.1'],
    logo: ['Logo du jeu', 'M5 18V6l7 7 7-7v12'],
    box: ['Boîte du jeu', 'M7 4h11v16H7zM7 4 4.6 6v13L7 20'],
    thumbs: ['Vignettes', 'M3.6 8h4.6v8H3.6zM9.8 8h4.6v8H9.8zM16 8h4.6v8H16z'],
};

/** Mots remplacés à l'affichage. Le deuxième groupe n'existe que dans « À la une ». */
const WORDS = [
    ['{bonjour}', 'Bonjour + prénom'],
    ['{membre}', 'Nom du membre'],
];

const SLIDE_WORDS = [
    ['{titre}', 'Titre'],
    ['{accroche}', 'Accroche'],
    ['{infos}', 'Infos'],
    ['{description}', 'Description'],
    ['{console}', 'Console'],
    ['{annee}', 'Année'],
    ['{genre}', 'Genre'],
    ['{developpeur}', 'Développeur'],
    ['{taille}', 'Taille du jeu'],
];

const ACTIONS = [
    ['', 'Rien'],
    ['smart', "Jouer s'il est installé, sinon ouvrir la fiche"],
    ['open', "Ouvrir la fiche ou lire l'annonce"],
    ['play', 'Jouer'],
    ['install', 'Installer le jeu'],
    ['video', 'Voir la vidéo du jeu'],
    ['manual', 'Ouvrir la notice du jeu'],
    ['link', 'Ouvrir autre chose…'],
];

const HINTS = {
    smart: 'Quand le jeu est installé, le bouton le lance, et « Voir la fiche » devient « Jouer ».',
    play: 'Visible seulement chez les membres qui ont installé le jeu.',
    install: "Visible seulement si le jeu n'est pas encore installé.",
    video: 'Visible seulement si le jeu a une vidéo.',
    manual: 'Visible seulement si le jeu a une notice.',
};

const TONES = { '': '', soft: 'var(--doux)', sun: '#ffc861', accent: 'var(--acc)' };

const BOX = [370, 410];
const THUMBS = 96;

/** Élément sélectionné dans le bloc choisi. */
let held = null;
let zoomNow = 1;

const partsOf = (b) => b.parts || views.get(b.id)?.parts || [];
const slideKey = (s) => s && `${s.i.kind}:${s.i.id}`;

const imageUrl = (ref, w) =>
{
    if (!ref)
    {
        return '';
    }

    if (ref[0] === '/')
    {
        return sized(ref, w);
    }

    if (ref.startsWith('up:'))
    {
        return `/api/vitrine/images/${ref.slice(3)}?v=1&w=${w}`;
    }

    if (ref.startsWith('game:'))
    {
        return gameOf(ref.slice(5)) && backdropUrl(gameOf(ref.slice(5)));
    }

    return shareUrl(ref.slice(6).split('/')[0], 'thumb', ref.slice(ref.indexOf('/') + 1), `&w=${w}`);
};

const kickOf = ({ i }) =>
{
    if (i.kind === 'game')
    {
        return i.text || 'À la une';
    }

    if (i.kind === 'news')
    {
        return 'Actualité';
    }

    if (i.kind === 'event')
    {
        return countdown(i);
    }

    return '';
};

function words(text, s)
{
    if (!text.includes('{'))
    {
        return text;
    }

    const g = s?.g;
    const i = s?.i;

    let infos;

    if (g)
    {
        infos = facts({ ...g, title: i.title });
    }
    else if (i?.kind === 'event')
    {
        infos = `${day(i.date)} à ${hour(i.date)}`;
    }
    else
    {
        infos = '';
    }

    const values = {
        bonjour: hello(),
        membre: me.name,
        accroche: s && kickOf(s),
        titre: i?.title,
        infos: infos,
        description: (g ? g.notes : i?.text)?.replace(/\s*\n\s*/g, ' '),
        console: g?.platform,
        annee: g?.year,
        genre: g?.genre?.split(';')[0].trim(),
        developpeur: g?.developer,
        taille: g && size(g.size),
    };

    return text.replace(/\{(\w+)\}/g, (all, k) => (k in values ? values[k] || '' : all)).trim();
}

const rawText = (p, s) => p.texts?.[slideKey(s)] ?? p.text;

const showsOn = (p, s) =>
{
    if (p.hidden)
    {
        return false;
    }

    if (!s || !p.only)
    {
        return true;
    }

    if (p.only === 'games')
    {
        return !!s.g;
    }

    if (p.only === 'others')
    {
        return !s.g;
    }

    return p.only === slideKey(s);
};

const luminous = (hex) =>
{
    const [r, g, b] = [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16));
    return 0.299 * r + 0.587 * g + 0.114 * b > 150;
};

function partInside(p, s, thumbs)
{
    if (p.kind === 'text')
    {
        const e = el('div', {
            className: `t-libre ${p.font === 'title' ? 'titre' : ''}`,
            textContent: words(rawText(p, s), s),
        });

        const z = p.size || 18;

        let graisse;

        if (p.font === 'title')
        {
            if (p.bold)
            {
                graisse = 700;
            }
            else
            {
                graisse = 600;
            }
        }
        else if (p.bold)
        {
            graisse = 700;
        }
        else
        {
            graisse = 500;
        }

        Object.assign(e.style, {
            fontSize: z + 'px',
            textAlign: p.align,
            fontStyle: p.italic ? 'italic' : '',
            fontWeight: graisse,
            color: p.color[0] === '#' ? p.color : TONES[p.color],
        });

        if (p.lines)
        {
            e.classList.add('coupe');
            e.style.webkitLineClamp = p.lines;
        }

        return e.textContent ? e : null;
    }

    if (p.kind === 'button')
    {
        const z = p.size || 16;
        const text = words(rawText(p, s), s);

        const e = el('span', {
            className: `b-libre ${p.style}`,
            textContent:
                p.action === 'smart' && s && !s.g && text === 'Voir la fiche' ? 'Lire la suite' : text,
        });

        Object.assign(e.style, {
            fontSize: z + 'px',
            height: z * 3 + 'px',
            padding: `0 ${z * 1.5}px`,
            borderRadius: z * 1.5 + 'px',
        });

        if (s && !s.g && ['smart', 'open'].includes(p.action) && s.i.kind === 'image')
        {
            return null;
        }

        if (p.color)
        {
            let hex;

            if (p.color[0] === '#')
            {
                hex = p.color;
            }
            else
            {
                hex = p.color === 'sun' ? '#ffc861' : '#ff7d55';
            }

            if (p.style === 'outline')
            {
                e.style.color = hex;
            }
            else
            {
                e.style.background = p.style === 'glass' ? hex + '8c' : hex;
                e.style.color = luminous(hex) ? '#35242f' : '#fff8f1';
            }
        }

        return e;
    }

    if (p.kind === 'image')
    {
        const src = imageUrl(p.image, 640);

        if (src)
        {
            return el('img', {
                className: 'i-libre',
                src,
                alt: '',
                draggable: false,
                style: `width:${p.size || 240}px`,
            });
        }

        return null;
    }

    if (p.kind === 'logo')
    {
        const h = p.size || 160;
        const w = p.w || 432;

        const e = el(
            'div',
            { className: 'l-libre' },
            s.g?.hasLogo
                ? el('img', { src: artUrl(s.g, 'logo'), alt: s.i.title, draggable: false })
                : el('strong', { textContent: s.i.title, style: `font-size:${h * 0.35}px` }),
        );

        Object.assign(e.style, {
            height: h + 'px',
            width: (s.g?.hasLogo ? w : Math.max(w, 580)) + 'px',
            justifyContent: { center: 'center', right: 'flex-end' }[p.anchor] || 'flex-start',
        });

        return e;
    }

    if (p.kind === 'box')
    {
        if (!s.g)
        {
            return null;
        }

        const k = (p.size || 100) / 100;
        const e = el('div', { className: 'x-libre' }, box(s.g));

        Object.assign(e.style, { width: BOX[0] * k + 'px', height: BOX[1] * k + 'px' });
        e.style.setProperty('--u', (caseOf(s.g.platform)[3] < 140 ? 2.7 : 2.15) * k + 'px');
        return e;
    }

    return p.kind === 'thumbs' && thumbs ? el('div', { className: 'v-libre' }, thumbs) : null;
}

function place(node, p)
{
    const st = node.style;

    Object.assign(st, {
        top: p.y + 'px',
        left: '',
        right: '',
        translate: '',
        width: p.kind === 'text' && p.w ? `min(${p.w}px, 100%)` : '',
    });

    if (p.anchor === 'right')
    {
        st.right = p.x + 'px';
    }
    else if (p.anchor === 'center')
    {
        st.left = `calc(50% + ${p.x}px)`;
        st.translate = '-50% 0';
    }
    else
    {
        st.left = p.x + 'px';
    }

    if (p.kind === 'box')
    {
        st.zIndex = 1;
    }
    else
    {
        st.zIndex = p.kind === 'thumbs' ? 3 : 2;
    }
}

/** Pose tous les éléments d'un bloc pour une diapositive (null dans une bannière). */
function layParts(frame, b, s, thumbs)
{
    frame.slide = s;
    frame.thumbs = thumbs;

    frame.replaceChildren(
        ...partsOf(b)
            .filter((p) => showsOn(p, s))
            .map((p) =>
            {
                const inside = partInside(p, s, thumbs);

                if (!inside)
                {
                    return null;
                }

                const n = el('div', { className: 'libre', title: PARTS[p.kind][0] }, inside);
                n.dataset.part = p.id;
                place(n, p);
                return n;
            })
            .filter(Boolean),
    );

    if (chosen === b.id)
    {
        decorate();
    }
}

// ---------- sélection ----------
const frameOf = (id) => built.get(id)?.node.querySelector('.cadre-libre');
const nodeOf = (pid) => frameOf(chosen)?.querySelector(`[data-part="${CSS.escape(pid)}"]`);

const heldPart = () =>
{
    const b = current();
    return (b && held && partsOf(b).find((p) => p.id === held)) || null;
};

function take(pid)
{
    held = pid;
    decorate();
    renderPanel();
}

/** Cadre, poignées et petits outils autour de l'élément choisi. */
function decorate()
{
    for (const x of $('page').querySelectorAll('.libre .poi, .libre .menu-libre'))
    {
        x.remove();
    }

    for (const x of $('page').querySelectorAll('.libre.pris'))
    {
        x.classList.remove('pris');
    }

    const p = heldPart();
    const n = p && nodeOf(p.id);

    if (!n)
    {
        return;
    }

    n.classList.add('pris');

    if (p.kind === 'text')
    {
        n.append(el('i', { className: 'poi largeur', title: 'Largeur du texte' }));
    }

    if (p.kind !== 'thumbs')
    {
        n.append(el('i', { className: 'poi coin', title: 'Taille' }));
    }

    const bar = el(
        'div',
        { className: 'menu-libre' + (p.y < 60 ? ' dessous' : '') },
        el('b', { textContent: PARTS[p.kind][0] }),
        ['text', 'button'].includes(p.kind) &&
            tool('M4.4 19.6l.9-4L16 4.9l3.1 3.1L8.4 18.7zM13.6 7.3l3.1 3.1', 'Écrire', () => writeIn(p.id)),
        ['text', 'button', 'image'].includes(p.kind) && tool(IC.copy, 'Dupliquer', () => copyPart(p)),
        tool(IC.eye, 'Masquer', () =>
        {
            editPart(p.id, (x) => (x.hidden = true));
            take(null);
        }),
        tool(IC.bin, 'Supprimer', () => dropPart(p.id)),
    );

    n.append(bar);
}

// ---------- modifications ----------
/** La disposition d'origine devient modifiable au premier changement. */
function partsFor(b)
{
    if (!b.parts)
    {
        b.parts = structuredClone(partsOf(b));
    }

    return b.parts;
}

function editPart(pid, set, key, typing)
{
    const bid = chosen;

    change(
        () => set(partsFor(blocks().find((b) => b.id === bid)).find((p) => p.id === pid)),
        key && `${pid}/${key}`,
        typing,
    );
}

function dropPart(pid)
{
    const bid = chosen;
    held = null;

    change(() =>
    {
        const b = blocks().find((x) => x.id === bid);
        b.parts = partsFor(b).filter((p) => p.id !== pid);
    });

    toast('Élément supprimé. Ctrl+Z le rétablit.');
}

function addPart(p)
{
    const bid = chosen;
    const b = current();

    if (partsOf(b).length >= 40)
    {
        return toast('Un bloc contient 40 éléments au maximum.');
    }

    const full = {
        id: newId(),
        kind: 'text',
        text: '',
        anchor: 'left',
        x: 0,
        y: 0,
        w: 0,
        size: 0,
        font: 'text',
        bold: false,
        italic: false,
        align: 'left',
        color: '',
        style: 'main',
        lines: 0,
        action: '',
        link: '',
        image: '',
        only: '',
        hidden: false,
        texts: null,
        ...p,
    };

    held = full.id;
    change(() => partsFor(blocks().find((x) => x.id === bid)).push(full));
    return full.id;
}

const copyPart = (p) =>
    addPart({ ...structuredClone(p), id: newId(), x: p.x + (p.anchor === 'right' ? -24 : 24), y: p.y + 24 });

const freeSpot = (b) => ({
    x: b.kind === 'banner' ? 48 : 0,
    y: Math.round((b.height || (b.kind === 'hero' ? 700 : 340)) / 2) - 20,
});

const newPart = {
    text: (b) =>
    {
        const id = addPart({ kind: 'text', text: 'Votre texte', size: 24, w: 420, ...freeSpot(b) });
        setTimeout(() => writeIn(id, true), 60);
    },
    button: (b) =>
        addPart({
            kind: 'button',
            text: b.kind === 'hero' ? 'Voir la fiche' : 'Ouvrir',
            size: 16,
            action: b.kind === 'hero' ? 'open' : 'link',
            ...freeSpot(b),
        }),
    image: guard(async (b) =>
    {
        const [i] =
            (await choose({
                kinds: ['image', 'game', 'file'],
                only: 'image',
                single: true,
                title: 'Choisir une image',
            })) || [];

        if (i)
        {
            pick(b.id);

            let reference;

            if (i.kind === 'image')
            {
                reference = 'up:' + i.id;
            }
            else if (i.kind === 'game')
            {
                reference = 'game:' + i.id;
            }
            else
            {
                reference = `share:${i.id}/${i.path}`;
            }

            addPart({
                kind: 'image',
                size: 260,
                image: reference,
                ...freeSpot(b),
            });
        }
    }),
    logo: () => addPart({ kind: 'logo', y: 206, w: 432, size: 160 }),
    box: () => addPart({ kind: 'box', anchor: 'right', x: 30, y: 210, size: 100 }),
    thumbs: () => addPart({ kind: 'thumbs', y: 568 }),
};

/** Change l'accroche sans bouger l'élément. */
function anchored(anchor, left, width, frame)
{
    let position;

    if (anchor === 'right')
    {
        position = frame - left - width;
    }
    else if (anchor === 'center')
    {
        position = left - (frame - width) / 2;
    }
    else
    {
        position = left;
    }

    return {
        anchor,
        x: Math.round(position),
    };
}

const autoAnchor = (left, width, frame) =>
{
    const c = (left + width / 2) / frame;
    let ancrage;

    if (c < 0.38)
    {
        ancrage = 'left';
    }
    else if (c > 0.62)
    {
        ancrage = 'right';
    }
    else
    {
        ancrage = 'center';
    }

    return anchored(ancrage, left, width, frame);
};

/** Place et taille d'un élément, en pixels de la page réelle. */
function measure(n)
{
    const f = n.parentElement.getBoundingClientRect();
    const r = n.getBoundingClientRect();

    return {
        left: (r.left - f.left) / zoomNow,
        top: (r.top - f.top) / zoomNow,
        width: r.width / zoomNow,
        height: r.height / zoomNow,
        frame: f.width / zoomNow,
        tall: f.height / zoomNow,
    };
}

/** Écrit directement dans l'élément. Un texte qui suit le jeu n'est changé que pour la diapositive affichée. */
function writeIn(pid, all)
{
    const n = nodeOf(pid);
    const e = n?.querySelector('.t-libre, .b-libre');
    const s = n?.parentElement.slide;
    const p = partsOf(current()).find((x) => x.id === pid);

    if (!e)
    {
        return;
    }

    const alone = !!s && (p.texts?.[slideKey(s)] != null || p.text.includes('{'));
    n.querySelectorAll('.menu-libre, .poi').forEach((x) => x.remove());
    e.classList.remove('coupe');
    e.contentEditable = 'plaintext-only';
    e.dataset.champ = 'element';
    e.focus();
    getSelection().selectAllChildren(e);

    if (!all)
    {
        getSelection().collapseToEnd();
    }

    e.oninput = () =>
    {
        const text = e.innerText.replace(/\n$/, '').slice(0, 2000);

        editPart(
            pid,
            (x) =>
            {
                if (alone)
                {
                    x.texts = { ...x.texts, [slideKey(s)]: text };
                }
                else
                {
                    x.text = text;
                }
            },
            'texte',
            true,
        );
    };

    e.onkeydown = (ev) =>
    {
        ev.stopPropagation();

        if (ev.key === 'Escape' || (ev.key === 'Enter' && p.kind === 'button'))
        {
            ev.preventDefault();
            e.blur();
        }
    };

    e.onblur = () =>
    {
        e.onblur = null;
        e.contentEditable = 'false';
        delete e.dataset.champ;

        if (alone && dirty)
        {
            toast('Texte changé pour cette diapositive seulement.');
        }

        render();
        renderPanel();
    };
}

// ---------- souris ----------
function wireParts()
{
    const page = $('page');
    let mute = false; // le clic qui termine un déplacement ne doit rien ouvrir

    page.addEventListener(
        'click',
        (e) =>
        {
            if (mute)
            {
                mute = false;
                e.stopPropagation();
                e.preventDefault();
            }
        },
        true,
    );

    page.addEventListener('pointerdown', (e) =>
    {
        mute = false;

        if (e.button || e.target.isContentEditable || e.target.closest('.menu-libre, .outils'))
        {
            return;
        }

        const n = e.target.closest('.libre');
        const id = e.target.closest('.bloc')?.dataset.id;

        if (!n)
        {
            if (held && id === chosen)
            {
                take(null);
            }

            return;
        }

        if (chosen !== id)
        {
            held = null;
            pick(id);
        }

        const pid = n.dataset.part;
        const was = held === pid;
        const handle = e.target.classList.contains('poi') && e.target;

        if (!was)
        {
            take(pid);
        }

        if (!handle)
        {
            e.target.closest('.thumb') || e.preventDefault();
        }

        const p = structuredClone(partsOf(current()).find((x) => x.id === pid));
        const m = measure(n);
        const from = [e.clientX, e.clientY];

        const others = [...n.parentElement.children].filter((x) => x !== n && x.dataset.part).map(measure);

        let moved = false;
        let next = null;
        let node = n;

        const guides = el('div', { className: 'guides' });

        const move = (ev) =>
        {
            const dx = (ev.clientX - from[0]) / zoomNow;
            const dy = (ev.clientY - from[1]) / zoomNow;

            if (!moved && Math.hypot(ev.clientX - from[0], ev.clientY - from[1]) < 4)
            {
                return;
            }

            if (!moved)
            {
                moved = true;
                document.body.classList.add('glisse');
                node.querySelector('.menu-libre')?.remove();
                node.parentElement.append(guides);
            }

            if (handle)
            {
                if (handle.classList.contains('largeur'))
                {
                    next = { w: Math.round(Math.max(40, m.width + dx)) };
                }
                else
                {
                    next = scaled(
                        p,
                        Math.max(0.15, 1 + (Math.abs(dx) > Math.abs(dy) ? dx / m.width : dy / m.height)),
                    );
                }

                const q = { ...p, ...next };
                const fresh = partInside(q, n.parentElement.slide, n.parentElement.thumbs);

                if (fresh)
                {
                    node.firstChild.replaceWith(fresh);
                    place(node, q);
                    Object.assign(node.style, { left: m.left + 'px', right: '', translate: '' });
                }

                return;
            }

            let left = m.left + dx;
            let top = m.top + dy;

            const lines = [];

            if (!ev.altKey)
            {
                const near = (edges, marks) =>
                {
                    let best = null;

                    for (const [o, off] of edges)
                    {
                        for (const k of marks)
                        {
                            const d = k - (o + off);

                            if (Math.abs(d) < 7 && (!best || Math.abs(d) < Math.abs(best[0])))
                            {
                                best = [d, k];
                            }
                        }
                    }

                    return best;
                };

                const x = near(
                    [
                        [left, 0],
                        [left, m.width / 2],
                        [left, m.width],
                    ],
                    [
                        0,
                        m.frame / 2,
                        m.frame,
                        ...others.flatMap((o) => [o.left, o.left + o.width / 2, o.left + o.width]),
                    ],
                );

                const y = near(
                    [
                        [top, 0],
                        [top, m.height / 2],
                        [top, m.height],
                    ],
                    [
                        0,
                        m.tall / 2,
                        m.tall,
                        ...others.flatMap((o) => [o.top, o.top + o.height / 2, o.top + o.height]),
                    ],
                );

                if (x)
                {
                    left += x[0];
                    lines.push(el('i', { style: `left:${x[1]}px;top:0;bottom:0;width:0` }));
                }

                if (y)
                {
                    top += y[0];
                    lines.push(el('i', { style: `top:${y[1]}px;left:0;right:0;height:0` }));
                }
            }

            guides.replaceChildren(...lines);
            Object.assign(node.style, { left: left + 'px', top: top + 'px', right: '', translate: '' });
            next = { ...autoAnchor(left, m.width, m.frame), y: Math.round(top) };
        };

        const up = () =>
        {
            removeEventListener('pointermove', move);
            removeEventListener('pointerup', up);
            removeEventListener('pointercancel', up);
            document.body.classList.remove('glisse');
            guides.remove();

            if (!moved)
            {
                if (was && !handle && (p.kind === 'text' || p.kind === 'button'))
                {
                    writeIn(pid);
                }

                return;
            }

            mute = true;
            setTimeout(() => (mute = false), 50);

            if (handle)
            {
                Object.assign(next, anchored(p.anchor, m.left, measure(node).width, m.frame));
            }

            editPart(pid, (x) => Object.assign(x, next));
        };

        addEventListener('pointermove', move);
        addEventListener('pointerup', up);
        addEventListener('pointercancel', up);
    });
}

const usual = (p) => p.size || { text: 18, button: 16, image: 240, logo: 160, box: 100 }[p.kind];

function scaled(p, k)
{
    const [min, max] = {
        text: [8, 200],
        button: [10, 60],
        image: [24, 1700],
        logo: [30, 500],
        box: [20, 220],
    }[p.kind];

    const z = Math.max(min, Math.min(max, usual(p) * k));
    const r = z / usual(p);

    return { size: Math.round(z), ...(p.w && { w: Math.round(p.w * r) }) };
}

/** Flèches, Suppr, Échap et Entrée sur l'élément choisi. Vrai si la touche a servi. */
function partKey(e)
{
    const p = heldPart();

    if (!p)
    {
        return false;
    }

    const step = e.shiftKey ? 10 : 1;
    const way = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] }[e.key];

    if (way && !e.altKey)
    {
        editPart(
            p.id,
            (x) =>
            {
                x.x += way[0] * step * (x.anchor === 'right' ? -1 : 1);
                x.y += way[1] * step;
            },
            'fleches',
        );
    }
    else if (e.key === 'Delete' || e.key === 'Backspace')
    {
        dropPart(p.id);
    }
    else if (e.key === 'Escape')
    {
        take(null);
    }
    else if (e.key === 'Enter' && ['text', 'button'].includes(p.kind))
    {
        writeIn(p.id);
    }
    else if (e.ctrlKey && e.key.toLowerCase() === 'd')
    {
        copyPart(p);
    }
    else
    {
        return false;
    }

    e.preventDefault();
    return true;
}

// ---------- réglages ----------
const colorChoice = (label, value, names, set) =>
{
    const swatch = (v, css, title) =>
    {
        const x = el('button', { type: 'button', title, ariaLabel: title, onclick: () => set(v) });
        x.style.background = css;
        x.setAttribute('aria-pressed', String(value === v));
        return x;
    };

    const own = el('input', {
        type: 'color',
        value: value[0] === '#' ? value : '#ff7d55',
        title: 'Autre couleur',
        ariaLabel: 'Autre couleur',
    });

    own.onchange = () => set(own.value);
    return el(
        'div',
        { className: 'groupe' },
        el('span', { textContent: label }),
        el(
            'div',
            { className: 'couleurs' },
            names.map((n) => swatch(...n)),
            ['#ffffff', '#1b1218', ...COLORS.filter((c) => c && c !== '#33303a')].map((c) => swatch(c, c, c)),
            own,
        ),
    );
};

const THEME_INKS = [
    ['', 'linear-gradient(120deg, #fff8f1 50%, #35242f 50%)', "Couleur d'origine"],
    ['soft', '#e6cdd8', 'Doux'],
    ['sun', '#ffc861', 'Doré'],
    ['accent', '#ff7d55', "Couleur d'accent du thème"],
];

const numberField = (label, value, min, max, set) =>
{
    const i = el('input', { type: 'number', min, max, value });
    i.onchange = () => set(Math.max(min, Math.min(max, Math.round(+i.value) || 0)));
    return field(label, i);
};

const sizeField = (label, value, min, max, set) =>
{
    const r = el('input', { type: 'range', min, max, value, ariaLabel: label });
    const i = el('input', { type: 'number', min, max, value, ariaLabel: label });

    r.oninput = () =>
    {
        i.value = r.value;
        set(+r.value, true);
    };

    r.onchange = () => set(+r.value);
    i.onchange = () => set(Math.max(min, Math.min(max, +i.value || min)));
    return el(
        'div',
        { className: 'groupe' },
        el('span', { textContent: label }),
        el('div', { className: 'taille' }, r, i),
    );
};

/** Liste et ajout des éléments, dans les réglages du bloc. */
function partsSection(b)
{
    const list = partsOf(b);
    const has = (k) => list.some((p) => p.kind === k);

    const name = (p) =>
    {
        if (p.kind === 'text' || p.kind === 'button')
        {
            return words(p.text, frameOf(b.id)?.slide).split('\n')[0] || p.text || PARTS[p.kind][0];
        }

        return PARTS[p.kind][0];
    };

    return el(
        'div',
        { className: 'groupe' },
        el('span', { textContent: 'Éléments posés sur le bloc' }),
        el(
            'div',
            { className: 'ajouts' },
            [
                'text',
                'button',
                'image',
                ...(b.kind === 'hero' ? ['logo', 'box', 'thumbs'].filter((k) => !has(k)) : []),
            ].map((k) =>
            {
                const x = el(
                    'button',
                    { type: 'button', onclick: () => newPart[k](b) },
                    icon(PARTS[k][1]),
                    PARTS[k][0],
                );

                return x;
            }),
        ),
        el(
            'ul',
            { className: 'elements' },
            list.map((p) =>
            {
                const li = el(
                    'li',
                    {
                        className: 'element' + (p.hidden ? ' ecarte' : ''),
                        title: name(p),
                        onclick: () => take(p.id),
                    },
                    el('span', { className: 'mini' }, icon(PARTS[p.kind][1])),
                    el('span', { className: 't', textContent: name(p) }),
                    tool(IC.eye, p.hidden ? 'Afficher' : 'Masquer', () =>
                        editPart(p.id, (x) => (x.hidden = !x.hidden)),
                    ),
                    tool(IC.bin, 'Supprimer', () => dropPart(p.id)),
                );

                li.style.cursor = 'pointer';
                return li;
            }),
        ),
        b.parts &&
            b.kind === 'hero' &&
            el(
                'div',
                { className: 'actions' },
                btn("Disposition d'origine", () =>
                {
                    held = null;
                    edit(b.id, (x) => (x.parts = null));
                }),
            ),
    );
}

function partPanel(b, p)
{
    const s = frameOf(b.id)?.slide;
    const set = (f, key) => (v) => editPart(p.id, (x) => (x[f] = v), key);
    const heroic = b.kind === 'hero';

    const select = (label, value, options, on) =>
    {
        const x = el(
            'select',
            { onchange: () => on(x.value) },
            options.map(([v, t]) => el('option', { value: v, textContent: t })),
        );

        x.value = value;
        return field(label, x);
    };

    const pressed = (on, x) =>
    {
        x.setAttribute('aria-pressed', String(on));
        return x;
    };

    const area = (label, value, on, hint = '') =>
    {
        const x = el('textarea', { value, maxLength: 2000, rows: 2, placeholder: hint });

        x.oninput = () =>
        {
            on(x.value);
            redraw();
        };

        return [field(label, x), x];
    };

    const redraw = () =>
    {
        const f = frameOf(b.id);

        if (f)
        {
            layParts(f, current(), f.slide, f.thumbs);
        }
    };

    const out = [];

    if (p.kind === 'text' || p.kind === 'button')
    {
        const [f, box_] = area(heroic ? 'Texte, sur toutes les diapositives' : 'Texte', p.text, (v) =>
            editPart(p.id, (x) => (x.text = v), 'modele', true),
        );

        out.push(
            f,
            el(
                'div',
                { className: 'mots' },
                [...(heroic ? SLIDE_WORDS : []), ...WORDS].map(([w, t]) =>
                    el('button', {
                        type: 'button',
                        textContent: t,
                        title: `Insérer ${w}`,
                        onclick: () =>
                        {
                            box_.setRangeText(w, box_.selectionStart, box_.selectionEnd, 'end');
                            box_.oninput();
                            box_.focus();
                        },
                    }),
                ),
            ),
        );

        if (heroic && s)
        {
            out.push(
                area(
                    `Texte pour « ${s.i.title || 'cette image'} » seulement`,
                    p.texts?.[slideKey(s)] ?? '',
                    (v) =>
                        editPart(
                            p.id,
                            (x) =>
                            {
                                const t = { ...x.texts };

                                if (v)
                                {
                                    t[slideKey(s)] = v;
                                }
                                else
                                {
                                    delete t[slideKey(s)];
                                }

                                x.texts = Object.keys(t).length ? t : null;
                            },
                            'seul',
                            true,
                        ),
                    'Comme les autres diapositives',
                )[0],
            );
        }

        const z = (v, live) =>
        {
            if (live)
            {
                editPart(p.id, (x) => (x.size = v), 'taille', true);
                redraw();
            }
            else
            {
                editPart(p.id, (x) => (x.size = v), 'taille');
            }
        };

        out.push(
            sizeField(
                'Taille de police',
                usual(p),
                p.kind === 'text' ? 8 : 10,
                p.kind === 'text' ? 160 : 48,
                z,
            ),
        );
    }

    if (p.kind === 'text')
    {
        out.push(
            select(
                'Police',
                p.font,
                [
                    ['title', 'Titre du thème'],
                    ['text', 'Texte du thème'],
                ],
                set('font'),
            ),
            el(
                'div',
                { className: 'styles-texte' },
                pressed(
                    p.bold,
                    el('button', {
                        type: 'button',
                        textContent: 'G',
                        title: 'Gras',
                        style: 'font-weight:900',
                        onclick: () => set('bold')(!p.bold),
                    }),
                ),
                pressed(
                    p.italic,
                    el('button', {
                        type: 'button',
                        textContent: 'I',
                        title: 'Italique',
                        style: 'font-style:italic',
                        onclick: () => set('italic')(!p.italic),
                    }),
                ),
                [
                    ['left', 'À gauche', 'M4 6h16M4 12h10M4 18h13'],
                    ['center', 'Au centre', 'M4 6h16M7 12h10M5.5 18h13'],
                    ['right', 'À droite', 'M4 6h16M10 12h10M7 18h13'],
                ].map(([v, t, d]) =>
                    pressed(
                        p.align === v,
                        el(
                            'button',
                            { type: 'button', title: t, ariaLabel: t, onclick: () => set('align')(v) },
                            icon(d),
                        ),
                    ),
                ),
            ),
            colorChoice('Couleur', p.color, THEME_INKS, set('color')),
            el(
                'div',
                { className: 'deux-champs serre' },
                numberField('Largeur (0 : auto)', p.w, 0, 1800, set('w')),
                numberField('Lignes max. (0 : toutes)', p.lines, 0, 40, set('lines')),
            ),
        );
    }

    if (p.kind === 'button')
    {
        out.push(
            el(
                'div',
                { className: 'groupe' },
                el('span', { textContent: 'Apparence' }),
                el(
                    'div',
                    { className: 'choix-style' },
                    [
                        ['main', 'Principal'],
                        ['glass', 'Verre'],
                        ['light', 'Clair'],
                        ['outline', 'Contour'],
                    ].map(([v, t]) =>
                        pressed(
                            p.style === v,
                            el('button', { type: 'button', textContent: t, onclick: () => set('style')(v) }),
                        ),
                    ),
                ),
            ),
            colorChoice(
                'Couleur',
                p.color,
                THEME_INKS.filter((x) => x[0] !== 'soft'),
                set('color'),
            ),
        );
    }

    if (p.kind === 'image')
    {
        out.push(
            imageField(p.image, (v) =>
            {
                pick(b.id, p.id);
                set('image')(v);
            }),
            sizeField('Largeur', usual(p), 24, 1600, (v, live) =>
            {
                if (!live)
                {
                    set('size')(v);
                }
            }),
        );
    }

    if (p.kind === 'logo')
    {
        out.push(
            sizeField('Hauteur du logo', usual(p), 30, 400, (v, live) =>
            {
                if (!live)
                {
                    editPart(p.id, (x) => Object.assign(x, scaled(x, v / usual(x))));
                }
            }),
        );
    }

    if (p.kind === 'box')
    {
        out.push(
            sizeField('Taille de la boîte, en %', usual(p), 20, 200, (v, live) =>
            {
                if (!live)
                {
                    set('size')(v);
                }
            }),
        );
    }

    if (['text', 'button', 'image'].includes(p.kind))
    {
        const game = !heroic && ['smart', 'open', 'play', 'install', 'video', 'manual'].includes(p.action);

        out.push(
            select('Au clic', p.action, ACTIONS, (v) =>
            {
                editPart(p.id, (x) =>
                {
                    x.action = v;

                    if (v && v !== 'link' && x.link && !x.link.startsWith('game:'))
                    {
                        x.link = '';
                    }
                });
            }),
            HINTS[p.action] && el('p', { className: 'muted', textContent: HINTS[p.action] }),
        );

        if (p.action === 'link')
        {
            out.push(
                linkField(
                    p.link,
                    (v) =>
                    {
                        pick(b.id, p.id);
                        set('link')(v);
                    },
                    'Destination',
                ),
            );
        }

        if (game)
        {
            out.push(
                el(
                    'div',
                    { className: 'groupe' },
                    el('span', { textContent: 'Jeu concerné' }),
                    el('strong', { textContent: p.link ? linkText(p.link) : 'Aucun jeu choisi' }),
                    btn(
                        p.link ? 'Changer' : 'Choisir un jeu',
                        guard(async () =>
                        {
                            const [i] =
                                (await choose({ kinds: ['game'], single: true, title: 'Choisir un jeu' })) ||
                                [];

                            if (i)
                            {
                                pick(b.id, p.id);
                                set('link')('game:' + i.id);
                            }
                        }),
                    ),
                ),
            );
        }

        if (p.kind === 'button' && (!p.action || (p.action === 'link' && !p.link) || (game && !p.link)))
        {
            out.push(
                el('p', {
                    className: 'bad',
                    textContent: p.action
                        ? "Sans destination, ce bouton n'apparaît pas dans le launcher."
                        : "Choisissez une action : ce bouton ne fait rien pour l'instant.",
                }),
            );
        }
    }

    if (heroic && p.kind !== 'thumbs')
    {
        out.push(
            select(
                'Affiché sur',
                p.only,
                [
                    ['', 'Toutes les diapositives'],
                    ['games', 'Les jeux seulement'],
                    ['others', 'Les annonces et les images seulement'],
                    ...(s || p.only.includes(':')
                        ? [
                            [
                                p.only.includes(':') ? p.only : slideKey(s),
                                p.only.includes(':') && p.only !== slideKey(s)
                                    ? 'Une autre diapositive'
                                    : `« ${s.i.title || 'cette image'} » seulement`,
                            ],
                        ]
                        : []),
                ],
                set('only'),
            ),
        );
    }

    const re = (a) =>
    {
        const n = nodeOf(p.id);

        if (n)
        {
            const m = measure(n);
            editPart(p.id, (x) => Object.assign(x, anchored(a, m.left, m.width, m.frame)));
        }
    };

    const order = (way) =>
        editPart(p.id, () =>
        {
            const l = current().parts;
            const i = l.findIndex((x) => x.id === p.id);
            const [x] = l.splice(i, 1);

            if (way > 0)
            {
                l.push(x);
            }
            else
            {
                l.unshift(x);
            }
        });

    let libellePosition;

    if (p.anchor === 'left')
    {
        libellePosition = 'Depuis la gauche';
    }
    else if (p.anchor === 'right')
    {
        libellePosition = 'Depuis la droite';
    }
    else
    {
        libellePosition = 'Depuis le centre';
    }

    out.push(
        el(
            'details',
            { open: $('droite').querySelector('details.place')?.open || false, className: 'place' },
            el('summary', { textContent: 'Position précise' }),
            el(
                'div',
                {},
                select(
                    'Accroché',
                    p.anchor,
                    [
                        ['left', 'À gauche'],
                        ['center', 'Au centre'],
                        ['right', 'À droite'],
                    ],
                    re,
                ),
                el(
                    'div',
                    { className: 'deux-champs serre' },
                    numberField(libellePosition, p.x, -2000, 2000, set('x')),
                    numberField('Depuis le haut', p.y, -200, 1200, set('y')),
                ),
                ['text', 'button', 'image', 'logo'].includes(p.kind) &&
                    el(
                        'div',
                        { className: 'actions' },
                        btn('Devant', () => order(1)),
                        btn('Derrière', () => order(-1)),
                    ),
            ),
        ),
    );

    out.push(
        el(
            'div',
            { className: 'actions' },
            ['text', 'button', 'image'].includes(p.kind) && btn('Dupliquer', () => copyPart(p)),
            btn(p.hidden ? 'Afficher' : 'Masquer', () => editPart(p.id, (x) => (x.hidden = !x.hidden))),
            btn('Supprimer', () => dropPart(p.id)),
        ),
    );

    return [
        el(
            'div',
            { className: 'retour-bloc' },
            tool('M14 5l-7 7 7 7', `Réglages du bloc ${KINDS[b.kind].name}`, () => take(null)),
            el('h2', { textContent: PARTS[p.kind][0] }),
        ),
        el(
            'div',
            { className: 'reglages' },
            out.filter(Boolean),
            el('p', {
                className: 'muted',
                textContent:
                    "Glissez l'élément sur la page. Flèches : 1 px, Maj + flèches : 10 px. Alt en glissant : sans aimantation.",
            }),
        ),
    ];
}
