'use strict';

/* Éditeur de l'accueil et du Store. Chaque changement est enregistré dans un brouillon ; « Publier » (ou « En direct ») l'envoie à tous les launchers ouverts. */
let info;
let me;
let pageName = location.hash === '#store' ? 'store' : 'home';

let doc = { home: [], store: [] };
let server = { revision: 0, articles: [], trends: { days: 30, pinned: [], excluded: [] } };

let views = new Map();
let chosen = null;
let tab = 'blocs';
let role = 'member';
let wide_ = 1600;
let live = false;
let shares = [];
let ranking = [];

let past = [];
let future = [];
let pastKey = '';
let saving = null;
let dirty = false;
let blocked = false;

const RANKS = [
    ['guest', 'Invité'],
    ['member', 'Membre'],
    ['moderator', 'Modérateur'],
    ['admin', 'Administrateur'],
    ['founder', 'Fondateur'],
];

const rankOf = (r) => RANKS.findIndex((x) => x[0] === r);
const COLORS = ['', '#c9300f', '#a3216b', '#6b3fa0', '#2f55b5', '#0f6d7c', '#1d6b45', '#8a5a00', '#33303a'];

const IC = {
    up: 'M12 19V5M6 11l6-6 6 6',
    down: 'M12 5v14M6 13l6 6 6-6',
    copy: 'M8 8h11v11H8zM5 15V5h10',
    eye: 'M2.6 12S6 5.6 12 5.6 21.4 12 21.4 12 18 18.4 12 18.4 2.6 12 2.6 12zM12 14.6a2.6 2.6 0 1 0 0-5.2 2.6 2.6 0 0 0 0 5.2z',
    bin: 'M5 7h14M9.4 7V4.6h5.2V7M7 7l.9 12.6h8.2L17 7',
    grip: 'M9 6h.1M15 6h.1M9 12h.1M15 12h.1M9 18h.1M15 18h.1',
    undo: 'M4 9.4h10a5.6 5.6 0 0 1 0 11.2H8M8 5.4l-4 4 4 4',
    redo: 'M20 9.4H10a5.6 5.6 0 0 0 0 11.2h6M16 5.4l4 4-4 4',
    cross: 'M6 6l12 12M18 6 6 18',
    pin: 'M9 4h6l-1 6 3 3H7l3-3zM12 13v7',
    half: 'M4 5h7v14H4zM14 5h6v14h-6z',
    no: 'M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18zM5.8 5.8l12.4 12.4',
};

const tool = (d, label, onclick, disabled) =>
    el(
        'button',
        {
            type: 'button',
            title: label,
            ariaLabel: label,
            disabled: !!disabled,
            onclick: (e) =>
            {
                e.stopPropagation();
                onclick();
            },
        },
        icon(d),
    );

const blocks = () => doc[pageName];
const current = () => blocks().find((b) => b.id === chosen);

const newId = () =>
    [...crypto.getRandomValues(new Uint8Array(6))].map((b) => b.toString(16).padStart(2, '0')).join('');

const byKey = (id, name) =>
    [...$('page').querySelectorAll('.bloc')].find((x) => x.dataset.id === id)?.querySelector(name);

function signedOut()
{
    location.href = '/admin.html';
}

// ---------- modifications, annulation, enregistrement ----------
/** Modifie le brouillon. Des changements de même clé (la frappe d'un titre) s'annulent en une fois. */
function change(run, key = '', typing = false)
{
    if (!key || key !== pastKey)
    {
        past.push(JSON.stringify(doc));

        if (past.length > 100)
        {
            past.shift();
        }
    }

    pastKey = key;
    future = [];
    run();
    touched(typing);
}

function touched(typing)
{
    dirty = true;
    renderBar();
    clearTimeout(saving);
    saving = setTimeout(save, 700);

    if (!typing)
    {
        render();
        renderPanel();
        refreshPreview();
    }
}

function jump(from, to)
{
    if (!from.length)
    {
        return;
    }

    to.push(JSON.stringify(doc));
    doc = JSON.parse(from.pop());
    pastKey = '';

    if (!current())
    {
        chosen = null;
    }

    if (!heldPart())
    {
        held = null;
    }

    touched();
}

let queue = Promise.resolve();

/** Une seule demande à la fois : le numéro de révision suit. */
function save(publish = live)
{
    clearTimeout(saving);

    queue = queue.then(async () =>
    {
        if (blocked || (!dirty && !publish))
        {
            return;
        }

        dirty = false;
        renderBar();

        try
        {
            const a = await api('/admin/vitrine', 'PUT', {
                revision: server.revision,
                home: doc.home,
                store: doc.store,
                publish,
            });

            server = {
                ...server,
                revision: a.revision,
                pending: a.pending,
                published: a.published,
                publishedBy: a.publishedBy,
            };
        }
        catch (e)
        {
            dirty = true;

            if (e.status === 409)
            {
                blocked = true;

                if (await ask(e.message.replace('. ', ' ? '), 'Recharger'))
                {
                    dirty = false;
                    location.reload();
                }
            }
            else
            {
                toast(e.message);
            }
        }

        renderBar();
    });

    return queue;
}

addEventListener('beforeunload', (e) =>
{
    if (dirty)
    {
        save();
        e.preventDefault();
    }
});

let previewAsked = 0;
let previewTimer;

function refreshPreview(wait = 120)
{
    clearTimeout(previewTimer);

    previewTimer = setTimeout(
        guard(async () =>
        {
            const n = ++previewAsked;
            const p = pageName;

            const r = await api('/admin/vitrine/preview', 'POST', {
                blocks: doc[p],
                role,
                home: p === 'home',
            });

            if (n !== previewAsked || p !== pageName)
            {
                return;
            }

            views = new Map(r.blocks.map((b) => [b.id, b]));
            render();
        }),
        wait,
    );
}

// ---------- barre du haut ----------
function renderBar()
{
    const pressed = (on, b) =>
    {
        b.setAttribute('aria-pressed', String(on));
        return b;
    };

    const select = (label, value, options, set) =>
    {
        const s = el(
            'select',
            { ariaLabel: label, title: label, onchange: () => set(s.value) },
            options.map(([v, t]) => el('option', { value: v, textContent: t })),
        );

        s.value = value;
        return s;
    };

    let state;

    if (blocked)
    {
        state = 'Rechargement nécessaire';
    }
    else if (dirty)
    {
        state = 'Enregistrement…';
    }
    else if (server.pending)
    {
        state = 'Brouillon enregistré, pas encore publié';
    }
    else if (server.published)
    {
        state = `Publié ${when(server.published)}`;
    }
    else
    {
        state = "Pages d'origine";
    }

    const go = (p) =>
    {
        if (p === pageName)
        {
            return;
        }

        pageName = p;
        chosen = null;
        history.replaceState(null, '', '#' + p);
        views = new Map();
        built.clear();
        render();
        renderBar();
        renderPanel();
        refreshPreview(0);
        $('scene').scrollTop = 0;
    };

    $('barre').replaceChildren(
        el('a', { className: 'btn', href: '/admin.html', textContent: 'Backoffice' }),
        el(
            'div',
            { className: 'onglets' },
            [
                ['home', 'Accueil'],
                ['store', 'Store'],
            ].map(([id, t]) =>
                pressed(
                    id === pageName,
                    el('button', { type: 'button', textContent: t, onclick: () => go(id) }),
                ),
            ),
        ),
        el(
            'button',
            {
                type: 'button',
                className: 'btn rond',
                title: 'Annuler (Ctrl+Z)',
                ariaLabel: 'Annuler',
                disabled: !past.length,
                onclick: () => jump(past, future),
            },
            icon(IC.undo),
        ),
        el(
            'button',
            {
                type: 'button',
                className: 'btn rond',
                title: 'Rétablir (Ctrl+Y)',
                ariaLabel: 'Rétablir',
                disabled: !future.length,
                onclick: () => jump(future, past),
            },
            icon(IC.redo),
        ),
        select(
            'Voir la page comme',
            role,
            RANKS.slice(0, rankOf(me.role) + 1).map(([id, t]) => [id, `Vu par : ${t}`]),
            (v) =>
            {
                role = v;
                refreshPreview(0);
            },
        ),
        el(
            'span',
            { className: 'large' },
            select(
                "Largeur de l'écran",
                String(wide_),
                [
                    ['1280', 'Écran 1280'],
                    ['1600', 'Écran 1600'],
                    ['1920', 'Écran 1920'],
                ],
                (v) =>
                {
                    wide_ = +v;
                    fitScene();
                },
            ),
        ),
        el(
            'div',
            { className: 'fin' },
            el('span', {
                className: 'etat-pub' + (dirty || server.pending ? ' attente' : ''),
                textContent: state,
            }),
            check('En direct', live, (e) =>
            {
                live = e.target.checked;

                if (live)
                {
                    dirty = true;
                    save(true);
                    toast("Chaque changement s'affiche aussitôt dans les launchers.");
                }

                renderBar();
            }),
            !live &&
                btn(
                    'Publier',
                    async () =>
                    {
                        dirty = true;
                        await save(true);

                        if (!dirty)
                        {
                            toast('Publié. Les launchers ouverts se mettent à jour tout seuls.');
                        }
                    },
                    true,
                ),
        ),
    );

    $('barre')
        .querySelector('.btn.main')
        ?.toggleAttribute('disabled', blocked || (!server.pending && !dirty));
}

// ---------- page ----------
function fitScene()
{
    const z = Math.max(0.25, $('scene').clientWidth / wide_);
    zoomNow = z;
    $('scene').style.setProperty('--zoom', z);
    $('scene').style.setProperty('--large', wide_ + 'px');
}

/** Texte modifiable directement sur la page. */
function editable(tag, b, field, empty, max, className = '')
{
    const e = el(tag, { className, textContent: b[field] });
    e.contentEditable = 'plaintext-only';
    e.dataset.vide = empty;
    e.dataset.champ = field;
    e.spellcheck = true;
    e.setAttribute('role', 'textbox');
    e.setAttribute('aria-label', empty);

    e.addEventListener('input', () =>
    {
        if (e.textContent.length > max)
        {
            e.textContent = e.textContent.slice(0, max);
            getSelection().selectAllChildren(e);
            getSelection().collapseToEnd();
        }

        const text = e.innerText.replace(/\n$/, '');

        change(
            () =>
            {
                blocks().find((x) => x.id === b.id)[field] = text;
            },
            `${b.id}/${field}`,
            true,
        );

        const twin = $('droite').querySelector(`[data-champ="${field}"]`);

        if (twin && chosen === b.id)
        {
            twin.value = text;
        }
    });

    e.addEventListener('keydown', (ev) =>
    {
        if ((ev.key === 'Enter' && tag !== 'p') || ev.key === 'Escape')
        {
            ev.preventDefault();
            e.blur();
        }

        ev.stopPropagation();
    });

    return e;
}

const seeAll = (b) =>
    (b.kind === 'games' &&
        (b.source === 'platform' ||
            b.source === 'emulator' ||
            (pageName === 'home' && ['new', 'trends'].includes(b.source)))) ||
    (b.kind === 'consoles' && pageName === 'home');

function emptyText(b)
{
    const k = KINDS[b.kind];

    if (b.kind === 'news' || b.kind === 'events')
    {
        return [
            b.kind === 'news' ? 'Aucune actualité pour le moment.' : 'Aucun événement à venir.',
            b.kind === 'news' ? 'Écrire une actualité' : 'Créer un événement',
            () => articleForm(null, b.kind === 'news' ? 'news' : 'event'),
        ];
    }

    if (b.source === 'manual')
    {
        return ['Ce bloc est vide.', 'Choisir le contenu', () => addItems(b)];
    }

    if (b.source === 'folder')
    {
        return [
            b.param ? 'Ce dossier est vide.' : 'Aucun dossier choisi.',
            'Choisir un dossier',
            () => chooseFolder(b),
        ];
    }

    if (b.kind === 'shares')
    {
        return [
            'Aucun dossier partagé.',
            'Partager un dossier',
            () =>
            {
                location.href = '/admin.html#/dossiers';
            },
        ];
    }

    return [
        k.items || b.kind === 'consoles' || b.kind === 'platforms'
            ? 'Aucun jeu ne correspond.'
            : 'Rien à afficher.',
    ];
}

function content(b, view)
{
    const ink = (e) =>
    {
        if (b.textColor)
        {
            if (b.textColor[0] === '#')
            {
                e.style.color = b.textColor;
            }
            else
            {
                e.style.color = { soft: 'var(--mut)', sun: 'var(--sun)', accent: 'var(--acc)' }[b.textColor];
            }
        }

        return e;
    };

    const h = (cls = '') =>
    {
        const e = ink(editable('h2', b, 'title', 'Titre', 100, cls));

        if (b.titleSize)
        {
            e.style.fontSize = b.titleSize + 'px';
        }

        return e;
    };

    const p = () =>
    {
        const e = ink(editable('p', b, 'text', 'Votre texte', 4000));

        if (b.textSize)
        {
            e.style.fontSize = b.textSize + 'px';
        }

        return e;
    };

    if (b.kind === 'banner')
    {
        const plain = b.color === 'none' && !b.image;
        const frame = el('div', { className: 'cadre-libre' });
        const src = imageUrl(b.image, 1600);

        const box_ = el(
            'div',
            { className: `banniere ${b.style}${plain ? ' nue' : ''}` },
            src && el('img', { src, alt: '', draggable: false }),
            frame,
        );

        box_.style.height = (b.height || 340) + 'px';

        if (b.color[0] === '#')
        {
            box_.style.setProperty('--fond1', b.color);
            box_.style.setProperty('--fond2', `color-mix(in oklab, ${b.color} 62%, black)`);
        }

        layParts(frame, b, null);

        if (!frame.firstChild)
        {
            frame.append(
                el('div', {
                    className: 'vide',
                    textContent: view
                        ? 'Ajoutez un texte ou un bouton depuis les réglages, à droite.'
                        : 'Chargement…',
                }),
            );
        }

        return [box_];
    }

    if (b.kind === 'text')
    {
        return [el('div', { className: `texte ${b.style}` }, h(), p())];
    }

    const body = view && blockBody(b, view);
    const k = KINDS[b.kind];

    const head =
        !k.untitled &&
        !(b.style === 'deck' && !b.title) &&
        el(
            'div',
            { className: 'bloc-titre' },
            h(),
            seeAll(b) && el('span', { className: 'more', textContent: 'Tout voir' }),
        );

    if (body)
    {
        return [
            head,
            k.own && b.kind !== 'online' && el('p', { className: 'perso', textContent: k.own }),
            body,
        ];
    }

    if (!view)
    {
        return [head, el('div', { className: 'vide', textContent: 'Chargement…' })];
    }

    const [text, action, run] = emptyText(b);
    return [
        head,
        el(
            'div',
            { className: 'vide' },
            el('div', { textContent: `${k.name} : ${text} Le bloc reste invisible dans le launcher.` }),
            action && btn(action, run, true),
        ),
    ];
}

function labels(b)
{
    const now = Date.now();
    const list = [];

    if (b.hidden)
    {
        list.push('Masqué');
    }

    if (b.from && new Date(b.from) > now)
    {
        list.push(`À partir du ${day(b.from)} à ${hour(b.from)}`);
    }

    if (b.until)
    {
        list.push(new Date(b.until) <= now ? 'Terminé' : `Jusqu'au ${day(b.until)} à ${hour(b.until)}`);
    }

    if (b.audience !== 'guest')
    {
        list.push(`${RANKS[rankOf(b.audience)][1]}${b.audience === 'founder' ? '' : ' et plus'}`);
    }

    return list;
}

const absent = (b) =>
    b.hidden ||
    (b.from && new Date(b.from) > Date.now()) ||
    (b.until && new Date(b.until) <= Date.now()) ||
    rankOf(b.audience) > rankOf(role);

/** Les blocs inchangés gardent leur élément : un carrousel ne repart pas de zéro à chaque frappe. */
const built = new Map();

function render()
{
    const list = blocks();

    const focus =
        document.activeElement?.dataset?.champ && document.activeElement.closest('.bloc')?.dataset.id;

    const nodes = list.map((b, i) =>
    {
        const view = views.get(b.id);
        const sign = JSON.stringify([b, view, pageName]);

        let e = built.get(b.id);

        if (!e || (e.sign !== sign && focus !== b.id))
        {
            const node = el('div', { className: 'bloc' }, content(b, view));
            node.dataset.id = b.id;

            node.onclick = (ev) =>
            {
                ev.stopPropagation();

                if (chosen !== b.id)
                {
                    pick(b.id);
                }
            };

            node.append(el('div', { className: 'outils' }), el('div', { className: 'etiquettes' }));
            built.set(b.id, (e = { node, sign }));
        }

        const node = e.node;

        const grip = el(
            'span',
            { className: 'poignee', draggable: true, title: 'Faire glisser pour déplacer' },
            icon(IC.grip),
            KINDS[b.kind].name,
        );

        grip.ondragstart = (ev) =>
        {
            ev.dataTransfer.setData('text/plain', b.id);
            ev.dataTransfer.effectAllowed = 'move';
            ev.dataTransfer.setDragImage(node, 40, 20);
            drag = { id: b.id };
            setTimeout(() => node.classList.add('traine'));
        };

        grip.ondragend = () =>
        {
            drag = null;
            node.classList.remove('traine');
            drop.remove();
        };

        node.querySelector(':scope > .outils').replaceChildren(
            grip,
            tool(IC.up, 'Monter', () => move(b.id, i - 1), i === 0),
            tool(IC.down, 'Descendre', () => move(b.id, i + 1), i === list.length - 1),
            ...(KINDS[b.kind].full || b.style === 'deck'
                ? []
                : [
                    tool(IC.half, b.half ? 'Pleine largeur' : 'Demi-largeur', () =>
                        edit(b.id, (x) => (x.half = !x.half)),
                    ),
                ]),
            tool(IC.copy, 'Dupliquer', () => duplicate(b.id)),
            tool(IC.eye, b.hidden ? 'Afficher' : 'Masquer', () => edit(b.id, (x) => (x.hidden = !x.hidden))),
            tool(IC.bin, 'Supprimer', () => remove(b.id)),
        );

        node.querySelector(':scope > .etiquettes').replaceChildren(
            ...labels(b).map((t) => el('span', { textContent: t })),
        );

        node.classList.toggle('choisi', b.id === chosen);
        node.classList.toggle('absent', !!absent(b));
        node.classList.toggle('bord', b.kind === 'hero');
        return node;
    });

    for (const id of built.keys())
    {
        if (!list.some((b) => b.id === id))
        {
            built.delete(id);
        }
    }

    decorate();

    const out = [];
    const heroFirst = list[0]?.kind === 'hero' && !!views.get(list[0].id)?.items.length;

    for (let i = 0; i < nodes.length; i++)
    {
        // Deux demi-blocs qui se suivent partagent une ligne.
        if (halfOf(list[i]) && halfOf(list[i + 1]))
        {
            out.push(el('div', { className: 'duo' }, nodes[i], nodes[i + 1]));
            i++;
        }
        else
        {
            out.push(nodes[i]);
        }
    }

    if (pageName === 'store')
    {
        out.unshift(
            el(
                'div',
                { className: 'store-head', title: 'Toujours présent en haut du Store' },
                el('h1', { textContent: 'Store' }),
                el('input', {
                    type: 'search',
                    placeholder: 'Rechercher un jeu',
                    disabled: true,
                    ariaLabel: 'Recherche du Store',
                }),
            ),
            el(
                'div',
                { className: 'chips fixe', title: 'Toujours présent en haut du Store' },
                ['Tout', ...new Set(catalog.games.map((g) => g.platform))].map((p, i) =>
                    el('span', { className: 'btn' + (i ? '' : ' main'), textContent: p }),
                ),
            ),
        );
    }

    if (pageName === 'home' && !heroFirst)
    {
        out.unshift(
            el('h1', {
                className: 'bonjour',
                title: 'Affiché quand la page ne commence pas par un bloc « À la une »',
                textContent: hello(),
            }),
        );
    }

    if (!list.length)
    {
        out.push(
            el('div', { className: 'vide' }, 'Cette page est vide. Faites glisser un bloc depuis la gauche.'),
        );
    }

    const page = $('page');
    const y = $('scene').scrollTop;

    page.classList.toggle('sans-haut', pageName === 'home' && heroFirst);

    // Ne pas détacher les éléments déjà en place : la saisie en cours et le défilement des rangées seraient perdus.
    if (page.children.length !== out.length || out.some((n, i) => page.children[i] !== n))
    {
        if (focus)
        {
            out.forEach((n, i) =>
            {
                if (page.children[i] !== n)
                {
                    page.insertBefore(n, page.children[i] || null);
                }
            });
        }
        else
        {
            page.replaceChildren(...out);
        }

        while (page.children.length > out.length)
        {
            page.lastChild.remove();
        }

        $('scene').scrollTop = y;
    }
}

const halfOf = (b) => !!b && b.half && !KINDS[b.kind].full && b.style !== 'deck';

function pick(id, part = null)
{
    chosen = id;
    held = part;
    decorate();

    for (const n of $('page').querySelectorAll('.bloc'))
    {
        n.classList.toggle('choisi', n.dataset.id === id);
    }

    renderPanel();
}

function edit(id, set, key)
{
    change(() => set(blocks().find((b) => b.id === id)), key);
}

function move(id, to)
{
    const from = blocks().findIndex((b) => b.id === id);

    if (to < 0 || to >= blocks().length || to === from)
    {
        return;
    }

    change(() =>
    {
        const [b] = blocks().splice(from, 1);
        blocks().splice(to, 0, b);
    });

    built.get(id)?.node.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
}

function duplicate(id)
{
    const i = blocks().findIndex((b) => b.id === id);
    const copy = { ...structuredClone(blocks()[i]), id: newId() };

    chosen = copy.id;
    held = null;
    change(() => blocks().splice(i + 1, 0, copy));
}

function remove(id)
{
    held = null;

    if (chosen === id)
    {
        chosen = null;
    }

    change(() =>
    {
        doc[pageName] = blocks().filter((b) => b.id !== id);
    });

    toast('Bloc supprimé. Ctrl+Z le rétablit.');
}

function create(kind, at = blocks().length, more = {})
{
    if (blocks().length >= 40)
    {
        return toast('Une page contient 40 blocs au maximum.');
    }

    const k = KINDS[kind];

    const b = {
        id: newId(),
        kind,
        title: FIRST_TITLES[kind] || '',
        text: '',
        source: k.sources?.[0] || '',
        param: '',
        style: k.styles?.[0] || '',
        limit: k.max || 0,
        half: false,
        items: [],
        image: '',
        color: '',
        button: '',
        link: '',
        from: null,
        until: null,
        audience: 'guest',
        hidden: false,
        parts: null,
        height: 0,
        titleSize: 0,
        textSize: 0,
        textColor: '',
        ...more,
    };

    if (kind === 'platforms' || kind === 'hero')
    {
        b.title = '';
    }

    if (kind === 'banner' && !b.text)
    {
        b.text = 'Votre texte. Cliquez pour le changer, glissez-le pour le déplacer.';
    }

    chosen = b.id;
    held = null;
    change(() => blocks().splice(at, 0, b));
    setTimeout(() => built.get(b.id)?.node.scrollIntoView({ block: 'center', behavior: 'smooth' }), 160);
}

// ---------- glisser-déposer ----------
let drag = null;
const drop = el('div', { className: 'depot' });

/** Rang où tomberait le bloc : avant le premier dont le milieu est sous le pointeur. */
function dropAt(e)
{
    const nodes = [...$('page').querySelectorAll('.bloc')];

    let i = nodes.findIndex((n) =>
    {
        const r = n.getBoundingClientRect();
        const side = n.parentElement.className === 'duo';

        return (
            (e.clientY < r.top + r.height / 2 && !(side && e.clientX > r.right)) ||
            (side && e.clientY < r.bottom && e.clientX < r.left + r.width / 2)
        );
    });

    return i < 0 ? nodes.length : i;
}

function wireDrop()
{
    const scene = $('scene');

    scene.addEventListener('dragover', (e) =>
    {
        const files = e.dataTransfer.types.includes('Files');

        if (!drag && !files)
        {
            return;
        }

        e.preventDefault();
        e.dataTransfer.dropEffect = drag?.id ? 'move' : 'copy';

        if (files && targetOf(e))
        {
            return drop.remove();
        }

        const nodes = [...$('page').querySelectorAll('.bloc')];
        const at = nodes[dropAt(e)];
        const line_ = at?.closest('.duo') || at;

        if (line_ ? line_.previousElementSibling !== drop : $('page').lastElementChild !== drop)
        {
            $('page').insertBefore(drop, line_ || null);
        }
    });

    scene.addEventListener('dragleave', (e) =>
    {
        if (!scene.contains(e.relatedTarget))
        {
            drop.remove();
        }
    });

    scene.addEventListener(
        'drop',
        guard(async (e) =>
        {
            e.preventDefault();

            const at = dropAt(e);
            const d = drag;
            const target = targetOf(e);

            drop.remove();
            drag = null;

            if (d?.kind)
            {
                return create(d.kind, at);
            }

            if (d?.id)
            {
                const from = blocks().findIndex((b) => b.id === d.id);
                return move(d.id, from < at ? at - 1 : at);
            }

            const images = [...e.dataTransfer.files].filter((f) => f.type.startsWith('image/'));

            if (!images.length)
            {
                return toast(
                    'Déposez ici des images. Les vidéos et les autres fichiers se déposent dans un dossier partagé.',
                );
            }

            toast(images.length > 1 ? 'Envoi des images…' : "Envoi de l'image…");
            const refs = [];

            for (const f of images)
            {
                refs.push(await sendImage(f));
            }

            if (target?.kind === 'banner')
            {
                return edit(target.id, (b) => (b.image = refs[0]));
            }

            const items = refs.map((r) => ({ kind: 'image', id: r.slice(3) }));

            if (target)
            {
                edit(target.id, (b) =>
                {
                    b.source = 'manual';
                    b.items = [...b.items, ...items];
                });
            }
            else
            {
                create('photos', at, { source: 'manual', items });
            }
        }),
    );

    // Une image posée sur une bannière, un carrousel ou des photos s'y ajoute.
    const targetOf = (e) =>
    {
        const id = e.target.closest?.('.bloc')?.dataset.id;
        const b = blocks().find((x) => x.id === id);

        if (e.dataTransfer.types.includes('Files') && b && ['banner', 'photos', 'hero'].includes(b.kind))
        {
            return b;
        }

        return null;
    };
}

/** Réduit l'image et retire ses métadonnées avant l'envoi. */
async function sendImage(file)
{
    const img = await createImageBitmap(file).catch(() =>
    {
        throw new Error(`${file.name} n'est pas une image lisible.`);
    });

    const k = Math.min(1, 2200 / Math.max(img.width, img.height));
    const c = el('canvas', { width: Math.round(img.width * k), height: Math.round(img.height * k) });

    c.getContext('2d').drawImage(img, 0, 0, c.width, c.height);
    const blob = await new Promise((done) => c.toBlob(done, 'image/jpeg', 0.9));
    return (await api('/admin/vitrine/images', 'PUT', blob)).media;
}

const pickFiles = (accept, multiple) =>
    new Promise((done) =>
    {
        const i = el('input', { type: 'file', accept, multiple });
        i.onchange = () => done([...i.files]);
        i.oncancel = () => done([]);
        i.click();
    });

// ---------- panneau de gauche ----------
function renderLeft()
{
    const tabs = el(
        'div',
        { className: 'onglets' },
        [
            ['blocs', 'Blocs'],
            ['annonces', 'Annonces'],
            ['tendances', 'Tendances'],
        ].map(([id, t]) =>
        {
            const b = el('button', {
                type: 'button',
                textContent: t,
                onclick: () =>
                {
                    tab = id;
                    renderLeft();
                },
            });

            b.setAttribute('aria-pressed', String(id === tab));
            return b;
        }),
    );

    $('gauche').replaceChildren(
        tabs,
        ...{ blocs: palette, annonces: articlesPanel, tendances: trendsPanel }[tab]().filter(Boolean),
    );
}

function palette()
{
    const groups = [...new Set(Object.values(KINDS).map((k) => k.group))];

    const card = ([id, k]) =>
    {
        const b = el(
            'button',
            {
                type: 'button',
                draggable: true,
                onclick: () =>
                {
                    const i = blocks().findIndex((x) => x.id === chosen);
                    create(id, i < 0 ? undefined : i + 1);
                },
            },
            icon(k.icon),
            k.name,
            el('small', { textContent: k.help }),
        );

        b.ondragstart = (e) =>
        {
            e.dataTransfer.setData('text/plain', id);
            e.dataTransfer.effectAllowed = 'copy';
            drag = { kind: id };
        };

        b.ondragend = () =>
        {
            drag = null;
            drop.remove();
        };

        return b;
    };

    const back = (path, question, text) =>
        guard(async () =>
        {
            if (!(await ask(question, text)))
            {
                return;
            }

            const d = await api(path);

            change(() =>
            {
                doc[pageName] = d[pageName];
            });

            chosen = null;
            renderPanel();
        });

    return [
        ...groups.flatMap((g) => [
            el('h3', { textContent: g }),
            el(
                'div',
                { className: 'palette' },
                Object.entries(KINDS)
                    .filter(([, k]) => k.group === g)
                    .map(card),
            ),
        ]),
        el('h3', { textContent: 'Toute la page' }),
        el(
            'div',
            { className: 'reglages' },
            btn(
                'Revenir à la version publiée',
                back(
                    '/admin/vitrine/live',
                    'Abandonner les changements de cette page ? Elle redeviendra celle que voient les membres.',
                    'Abandonner',
                ),
            ),
            btn(
                "Remettre la page d'origine",
                back(
                    '/admin/vitrine/default',
                    "Remettre la page d'origine ? Vos blocs seront retirés du brouillon.",
                    'Remettre',
                ),
            ),
        ),
    ];
}

function articlesPanel()
{
    const now = Date.now();

    const card = (a) =>
    {
        let parution;

        if (a.kind === 'event')
        {
            parution = `${countdown(a)}, ${day(a.date)} à ${hour(a.date)}`;
        }
        else if (new Date(a.date) > now)
        {
            parution = `Paraîtra le ${day(a.date)} à ${hour(a.date)}`;
        }
        else
        {
            parution = `Parue ${when(a.date)}`;
        }

        return el(
            'button',
            { type: 'button', className: 'contenu', onclick: () => articleForm(a) },
            a.title,
            el('small', {
                textContent: [parution, a.pinned && 'épinglé'].filter(Boolean).join(', '),
            }),
        );
    };

    const part = (kind, title, add) =>
    {
        const l = server.articles.filter((a) => a.kind === kind);
        return [
            el('h3', { textContent: title }),
            el(
                'div',
                { className: 'contenus' },
                l.map(card),
                !l.length &&
                    el('p', {
                        className: 'muted',
                        textContent: kind === 'news' ? "Aucune pour l'instant." : "Aucun pour l'instant.",
                    }),
                btn(add, () => articleForm(null, kind)),
            ),
        ];
    };

    return [
        ...part('news', 'Actualités', 'Écrire une actualité'),
        ...part('event', 'Événements', 'Créer un événement'),
        el('p', {
            className: 'muted',
            textContent:
                'Une annonce enregistrée apparaît tout de suite dans les blocs Actualités, Événements et À la une déjà publiés.',
        }),
    ];
}

function trendsPanel()
{
    const t = server.trends;

    const days = el(
        'select',
        {},
        [
            [7, '7 derniers jours'],
            [30, '30 derniers jours'],
            [90, '3 derniers mois'],
            [0, 'Depuis toujours'],
        ].map(([v, x]) => el('option', { value: v, textContent: x })),
    );

    days.value = t.days;

    const put = guard(async (next) =>
    {
        await api('/admin/trends', 'PUT', next);
        server.trends = next;
        ranking = await api('/admin/trends?days=' + next.days);
        renderLeft();
        refreshPreview(0);
    });

    days.onchange = () => put({ ...t, days: +days.value });

    const played = new Map(ranking.map((r) => [r.gameId, r]));

    const order = [...new Set([...t.pinned, ...ranking.map((r) => r.gameId)])].filter(
        (id) => gameOf(id) && !t.excluded.includes(id),
    );

    const lineOf = (id, i) =>
    {
        const g = gameOf(id);
        const r = played.get(id);
        const at = t.pinned.indexOf(id);

        const pin = tool(IC.pin, at < 0 ? 'Imposer en tête' : 'Ne plus imposer', () =>
            put({ ...t, pinned: at < 0 ? [...t.pinned, id] : t.pinned.filter((x) => x !== id) }),
        );

        pin.setAttribute('aria-pressed', String(at >= 0));

        const swap = (way) =>
        {
            const p = [...t.pinned];
            [p[at], p[at + way]] = [p[at + way], p[at]];
            put({ ...t, pinned: p });
        };

        return el(
            'li',
            { className: 'element', title: g.title },
            el('span', { className: 'rang', textContent: i + 1 }),
            el(
                'span',
                { className: 't' },
                g.title,
                el('br'),
                el('small', {
                    className: 'muted',
                    textContent: r
                        ? `${time(r.seconds)}, ${plural(r.players, 'membre', 'membres')}`
                        : 'Choisi par vous',
                }),
            ),
            at > 0 && tool(IC.up, 'Monter', () => swap(-1)),
            pin,
            tool(IC.no, 'Écarter des tendances', () =>
                put({ ...t, pinned: t.pinned.filter((x) => x !== id), excluded: [...t.excluded, id] }),
            ),
        );
    };

    return [
        el('p', {
            className: 'muted',
            style: 'margin-top:16px',
            textContent:
                'Le classement suit le temps de jeu des membres. Imposez des jeux en tête, ou écartez-en.',
        }),
        el(
            'div',
            { className: 'reglages' },
            field('Période', days),
            btn(
                'Imposer un jeu',
                guard(async () =>
                {
                    const l = await choose({ kinds: ['game'], title: 'Jeux à imposer en tête' });

                    if (l?.length)
                    {
                        await put({
                            ...t,
                            pinned: [...new Set([...t.pinned, ...l.map((i) => i.id)])],
                            excluded: t.excluded.filter((x) => !l.some((i) => i.id === x)),
                        });
                    }
                }),
                true,
            ),
        ),
        el('h3', { textContent: 'Classement' }),
        order.length
            ? el('ol', { className: 'elements' }, order.slice(0, 30).map(lineOf))
            : el('p', { className: 'muted', textContent: 'Aucune partie sur cette période.' }),
        t.excluded.length > 0 && el('h3', { textContent: 'Écartés' }),
        t.excluded.length > 0 &&
            el(
                'ul',
                { className: 'elements' },
                t.excluded.map((id) =>
                    el(
                        'li',
                        { className: 'element ecarte' },
                        el('span', { className: 't', textContent: gameOf(id)?.title || 'Jeu retiré' }),
                        tool(IC.undo, 'Remettre', () =>
                            put({ ...t, excluded: t.excluded.filter((x) => x !== id) }),
                        ),
                    ),
                ),
            ),
    ];
}

// ---------- panneau de droite ----------
const local = (d) =>
{
    if (!d)
    {
        return '';
    }

    const x = new Date(d);
    return new Date(x - x.getTimezoneOffset() * 6e4).toISOString().slice(0, 16);
};

const utc = (v) => (v ? new Date(v).toISOString() : null);

function linkText(link)
{
    const [kind, ...rest] = (link || '').split(':');
    const id = rest.join(':');

    return (
        {
            game: () => `Jeu : ${gameOf(id)?.title || 'introuvable'}`,
            share: () => `Dossier : ${shares.find((s) => s.id === id.split('/')[0])?.name || 'introuvable'}`,
            platform: () => `Console : ${id}`,
            article: () => `Annonce : ${server.articles.find((a) => a.id === id)?.title || 'introuvable'}`,
            page: () => `Page : ${PAGES_[id] || id}`,
        }[kind]?.() || 'Aucun lien'
    );
}

const PAGES_ = {
    store: 'Store',
    library: 'Bibliothèque',
    community: 'Communauté',
    shares: 'Dossiers partagés',
    captures: 'Captures',
};

function itemName(i)
{
    return (
        i.title ||
        {
            game: () => gameOf(i.id)?.title,
            emulator: () => catalog.emulators.find((e) => e.id === i.id)?.title,
            share: () => shares.find((s) => s.id === i.id)?.name,
            file: () => i.path?.split('/').pop(),
            image: () => 'Image',
        }[i.kind]?.() ||
        server.articles.find((a) => a.id === i.id)?.title ||
        'Élément retiré'
    );
}

function itemPicture(i)
{
    const g = i.kind === 'game' && gameOf(i.id);

    let src;

    if (g)
    {
        src = g.hasCover && coverUrl(g);
    }
    else if (i.kind === 'image')
    {
        src = `/api/vitrine/images/${i.id}?v=1&w=320`;
    }
    else if (i.kind === 'file')
    {
        src = shareUrl(i.id, 'thumb', i.path, '&w=320');
    }
    else
    {
        src = null;
    }

    const m = el(
        'span',
        { className: 'mini' },
        src
            ? el('img', { src, alt: '', loading: 'lazy' })
            : icon(
                KINDS[
                    { emulator: 'emulators', share: 'shares', news: 'news', event: 'events' }[i.kind] ||
                          'games'
                ].icon,
            ),
    );

    m.querySelector('img')?.addEventListener('error', () => m.replaceChildren(icon(KINDS.files.icon)), {
        once: true,
    });

    return m;
}

/** Champ image d'un bloc ou d'un article : aperçu, choix, retrait. */
function imageField(value, set)
{
    let url;

    if (value.startsWith('up:'))
    {
        url = `/api/vitrine/images/${value.slice(3)}?v=1&w=640`;
    }
    else if (value.startsWith('game:'))
    {
        url = gameOf(value.slice(5)) && backdropUrl(gameOf(value.slice(5)));
    }
    else if (value)
    {
        url = shareUrl(value.slice(6).split('/')[0], 'thumb', value.slice(value.indexOf('/') + 1), '&w=640');
    }
    else
    {
        url = '';
    }

    return el(
        'div',
        { className: 'groupe' },
        el('span', { textContent: 'Image' }),
        el('div', { className: 'apercu' }, url ? el('img', { src: url, alt: '' }) : 'Aucune image'),
        el(
            'div',
            { className: 'actions' },
            btn(
                value ? 'Changer' : 'Choisir une image',
                guard(async () =>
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

                        set(reference);
                    }
                }),
            ),
            value && btn('Retirer', () => set('')),
        ),
    );
}

function linkField(value, set, label = 'Au clic, ouvrir')
{
    return el(
        'div',
        { className: 'groupe' },
        el('span', { textContent: label }),
        el('strong', { textContent: linkText(value) }),
        el(
            'div',
            { className: 'actions' },
            btn(
                value ? 'Changer' : 'Choisir un lien',
                guard(async () =>
                {
                    const v = await chooseLink();

                    if (v)
                    {
                        set(v);
                    }
                }),
            ),
            value && btn('Retirer', () => set('')),
        ),
    );
}

function elements(b)
{
    const list = el('ol', { className: 'elements' });

    const swap = (from, to) =>
        edit(b.id, (x) =>
        {
            const [i] = x.items.splice(from, 1);
            x.items.splice(to, 0, i);
        });

    b.items.forEach((i, n) =>
    {
        const e = el(
            'li',
            { className: 'element', draggable: true, title: itemName(i) },
            itemPicture(i),
            el('span', { className: 't', textContent: itemName(i) }),
            tool('M4.4 19.6l.9-4L16 4.9l3.1 3.1L8.4 18.7z', 'Changer le texte affiché', () =>
                formDialog(
                    itemName(i),
                    [
                        [
                            'title',
                            'Titre affiché',
                            {
                                value: i.title || '',
                                maxLength: 100,
                                placeholder: itemName({ ...i, title: '' }),
                            },
                        ],
                        ['text', 'Petit texte', { value: i.text || '', maxLength: 300 }],
                    ],
                    'Enregistrer',
                    (v) =>
                        edit(b.id, (x) =>
                        {
                            x.items[n] = {
                                ...x.items[n],
                                title: v.title.trim() || null,
                                text: v.text.trim() || null,
                            };
                        }),
                ),
            ),
            n > 0 && tool(IC.up, 'Monter', () => swap(n, n - 1)),
            tool(IC.cross, 'Retirer', () => edit(b.id, (x) => x.items.splice(n, 1))),
        );

        e.ondragstart = (ev) =>
        {
            ev.dataTransfer.setData('text/plain', 'element');
            list.from = n;
        };

        e.ondragend = () =>
        {
            list.from = null;
        };

        e.ondragover = (ev) =>
        {
            if (list.from == null)
            {
                return;
            }

            ev.preventDefault();
            e.classList.add('ici');
        };

        e.ondragleave = () => e.classList.remove('ici');

        e.ondrop = (ev) =>
        {
            ev.preventDefault();

            if (list.from != null && list.from !== n)
            {
                swap(list.from, list.from < n ? n - 1 : n);
            }
        };

        list.append(e);
    });

    return el(
        'div',
        { className: 'groupe' },
        el('span', {
            textContent: b.items.length
                ? `${plural(b.items.length, 'élément', 'éléments')}, à glisser pour changer l'ordre`
                : 'Aucun élément choisi',
        }),
        list,
        el(
            'div',
            { className: 'actions' },
            btn('Ajouter', () => addItems(b), true),
        ),
    );
}

const addItems = guard(async (b) =>
{
    const k = KINDS[b.kind];

    const l = await choose({
        kinds: k.items,
        only: k.only,
        title: `Ajouter : ${k.name.toLowerCase()}`,
        video: b.kind === 'videos',
    });

    if (l?.length)
    {
        edit(b.id, (x) =>
        {
            x.source = k.sources?.includes('manual') ? 'manual' : x.source;
            x.items = [...x.items, ...l].slice(0, 60);
        });
    }
});

const chooseFolder = guard(async (b) =>
{
    const v = await choose({ kinds: ['file'], folder: true, title: 'Choisir un dossier' });

    if (v)
    {
        edit(b.id, (x) =>
        {
            x.source = 'folder';
            x.param = v[0].path ? `${v[0].id}/${v[0].path}` : v[0].id;
        });
    }
});

function renderPanel()
{
    const b = current();

    if (!b)
    {
        return $('droite').replaceChildren(
            el('h2', { textContent: pageName === 'home' ? 'Accueil' : 'Store' }),
            el(
                'div',
                { className: 'reglages' },
                el('p', {
                    className: 'muted',
                    textContent:
                        'Cliquez sur un bloc de la page pour le régler. Les titres et les textes se modifient directement sur la page.',
                }),
                el('p', {
                    className: 'muted',
                    textContent:
                        'Dans « À la une » et les bannières, chaque texte, bouton ou image se glisse où vous voulez.',
                }),
                el('p', {
                    className: 'muted',
                    textContent: 'Faites glisser un bloc depuis la gauche, ou une image depuis votre PC.',
                }),
                el('p', {
                    className: 'muted',
                    textContent:
                        "Le brouillon s'enregistre tout seul. Les membres ne le voient qu'après « Publier ».",
                }),
            ),
        );
    }

    const p = heldPart();

    if (p)
    {
        const y = $('droite').dataset.id === p.id ? $('droite').scrollTop : 0;
        $('droite').replaceChildren(...partPanel(b, p));
        $('droite').dataset.id = p.id;
        $('droite').scrollTop = y;
        return;
    }

    const k = KINDS[b.kind];
    const set = (f, key) => (v) => edit(b.id, (x) => (x[f] = v), key);
    const free = b.kind === 'hero' || b.kind === 'banner';

    const input = (f, label, max, tag = 'input') =>
    {
        const i = el(tag, { value: b[f], maxLength: max });
        i.dataset.champ = f;

        i.oninput = () =>
        {
            change(
                () =>
                {
                    blocks().find((x) => x.id === b.id)[f] = i.value;
                },
                `${b.id}/${f}`,
                true,
            );

            const t = byKey(b.id, `[data-champ="${f}"]`);

            if (t)
            {
                t.textContent = i.value;
            }
            else
            {
                render();
            }
        };

        return field(label, i);
    };

    const select = (label, value, options, on) =>
    {
        const s = el(
            'select',
            { onchange: () => on(s.value) },
            options.map(([v, t]) => el('option', { value: v, textContent: t })),
        );

        s.value = value;
        return field(label, s);
    };

    const moment = (f, label) =>
    {
        const i = el('input', { type: 'datetime-local', value: local(b[f]) });
        i.onchange = () => set(f)(utc(i.value));
        return field(label, i);
    };

    const platforms = [...new Set(catalog.games.map((g) => g.platform))].sort();

    const genres = [
        ...new Set(
            catalog.games.flatMap((g) => (g.genre || '').split(';').map((x) => x.trim())).filter(Boolean),
        ),
    ].sort((x, y) => x.localeCompare(y));

    const source = {
        platform: () =>
            select('Console', b.param, [['', 'Choisir…'], ...platforms.map((p) => [p, p])], set('param')),
        genre: () => select('Genre', b.param, [['', 'Choisir…'], ...genres.map((g) => [g, g])], set('param')),
        emulator: () =>
            select(
                'Émulateur',
                b.param,
                [['', 'Choisir…'], ...catalog.emulators.map((e) => [e.id, e.title])],
                set('param'),
            ),
        manual: () => elements(b),
        folder: () =>
            el(
                'div',
                { className: 'groupe' },
                el('span', { textContent: 'Dossier' }),
                el('strong', {
                    textContent: b.param
                        ? [
                            shares.find((s) => s.id === b.param.split('/')[0])?.name || 'Répertoire retiré',
                            ...b.param.split('/').slice(1),
                        ].join(' / ')
                        : 'Aucun',
                }),
                el(
                    'div',
                    { className: 'actions' },
                    btn(b.param ? 'Changer' : 'Choisir un dossier', () => chooseFolder(b)),
                ),
            ),
    }[b.source];

    const styles =
        k.styles &&
        el(
            'div',
            { className: 'groupe' },
            el('span', { textContent: k.banner ? "Assombrir l'image" : 'Présentation' }),
            el(
                'div',
                { className: 'choix-style' },
                k.styles.map((s) =>
                {
                    const x = el('button', {
                        type: 'button',
                        textContent: k.banner ? { left: 'À gauche', center: 'Partout' }[s] : STYLES[s],
                        onclick: () => set('style')(s),
                    });

                    x.setAttribute('aria-pressed', String(b.style === s));
                    return x;
                }),
            ),
        );

    const limit =
        k.max &&
        b.source !== 'manual' &&
        (() =>
        {
            const i = el('input', { type: 'number', min: 1, max: 60, value: b.limit || k.max });
            i.onchange = () => set('limit')(Math.max(1, Math.min(60, +i.value || k.max)));
            return field(
                b.kind === 'platforms' ? 'Jeux par console, au maximum' : "Nombre d'éléments, au maximum",
                i,
            );
        })();

    const colors =
        k.banner &&
        el(
            'div',
            { className: 'groupe' },
            el('span', { textContent: "Couleur, quand il n'y a pas d'image" }),
            el(
                'div',
                { className: 'couleurs' },
                [...COLORS, 'none'].map((c) =>
                {
                    const name = c === 'none' ? 'Sans fond' : c || "Couleur d'origine";

                    const x = el('button', {
                        type: 'button',
                        ariaLabel: name,
                        title: name,
                        onclick: () => set('color')(c),
                    });

                    if (c === 'none')
                    {
                        x.style.background =
                            'repeating-conic-gradient(#8a7484 0 25%, #4b3645 0 50%) 0 / 12px 12px';
                    }
                    else
                    {
                        x.style.background = c || 'linear-gradient(120deg, #a84a34, #6d2750)';
                    }

                    x.setAttribute('aria-pressed', String(b.color === c));
                    return x;
                }),
            ),
        );

    const live = (f, sel) => (v, now) =>
    {
        if (now)
        {
            edit_(f, v);

            for (const t of built.get(b.id)?.node.querySelectorAll(sel) || [])
            {
                t.style.fontSize = v + 'px';
            }
        }
        else
        {
            edit(b.id, (x) => (x[f] = v), `${b.id}/${f}`);
        }
    };

    const edit_ = (f, v) =>
        change(
            () =>
            {
                blocks().find((x) => x.id === b.id)[f] = v;
            },
            `${b.id}/${f}`,
            true,
        );

    const planned = b.from || b.until || b.audience !== 'guest';
    const open = $('droite').querySelector('details')?.open && $('droite').dataset.id === b.id;

    const y = $('droite').dataset.id === b.id ? $('droite').scrollTop : 0;
    $('droite').dataset.id = b.id;

    $('droite').replaceChildren(
        el('h2', { textContent: k.name }),
        el(
            'div',
            { className: 'reglages' },
            free && partsSection(b),
            !k.untitled && !free && input('title', 'Titre', 100),
            b.kind === 'text' && input('text', 'Texte', 4000, 'textarea'),
            !free &&
                sizeField(
                    'Taille du titre',
                    b.titleSize || (b.kind === 'text' ? 34 : 27),
                    14,
                    90,
                    live('titleSize', '.bloc-titre h2, .texte h2, .shelf h2'),
                ),
            b.kind === 'text' &&
                sizeField('Taille du texte', b.textSize || 18, 10, 60, live('textSize', '.texte p')),
            !free &&
                colorChoice(
                    'Couleur du titre' + (b.kind === 'text' ? ' et du texte' : ''),
                    b.textColor || '',
                    THEME_INKS,
                    set('textColor'),
                ),
            k.own && el('p', { className: 'muted', textContent: k.own }),
            k.sources &&
                select(
                    'Contenu',
                    b.source,
                    k.sources.map((s) => [s, SOURCES[s]]),
                    (v) =>
                        edit(b.id, (x) =>
                        {
                            x.source = v;
                            x.param = '';
                        }),
                ),
            source?.(),
            b.source === 'auto' &&
                el('p', {
                    className: 'muted',
                    textContent:
                        'La dernière partie du membre passe en premier, puis ses jeux installés, puis les jeux affichés ici.',
                }),
            ['news', 'events'].includes(b.kind) &&
                el(
                    'div',
                    { className: 'actions' },
                    btn(b.kind === 'news' ? 'Écrire une actualité' : 'Créer un événement', () =>
                        articleForm(null, b.kind === 'news' ? 'news' : 'event'),
                    ),
                ),
            (!k.banner || b.image) && styles,
            b.style === 'deck' &&
                el('p', { className: 'muted', textContent: 'Le présentoir demande au moins 8 jeux.' }),
            limit,
            k.banner && imageField(b.image, set('image')),
            colors,
            free &&
                sizeField('Hauteur du bloc', b.height || (k.banner ? 340 : 700), 160, 1000, (v, now) =>
                {
                    if (!now)
                    {
                        set('height')(v);
                    }
                }),
            !k.full &&
                b.style !== 'deck' &&
                check('Demi-largeur', b.half, (e) => set('half')(e.target.checked)),
            el(
                'details',
                { open: !!(open || planned) },
                el('summary', { textContent: 'Qui le voit, et quand' }),
                el(
                    'div',
                    {},
                    select(
                        'Visible par',
                        b.audience,
                        RANKS.map(([v, t]) =>
                        {
                            let lecteurs;

                            if (v === 'guest')
                            {
                                lecteurs = 'Tout le monde';
                            }
                            else if (v === 'founder')
                            {
                                lecteurs = 'Fondateurs';
                            }
                            else
                            {
                                lecteurs = `${t}s et plus`;
                            }

                            return [v, lecteurs];
                        }),
                        set('audience'),
                    ),
                    moment('from', 'À partir du'),
                    moment('until', "Jusqu'au"),
                ),
            ),
            check('Masquer ce bloc', b.hidden, (e) => set('hidden')(e.target.checked)),
            el(
                'div',
                { className: 'actions' },
                btn('Dupliquer', () => duplicate(b.id)),
                btn('Supprimer', () => remove(b.id)),
            ),
        ),
    );

    $('droite').scrollTop = y;
}

// ---------- choisir des éléments ----------
const CHOICES = {
    game: 'Jeux',
    emulator: 'Émulateurs',
    share: 'Dossiers partagés',
    file: 'Fichiers partagés',
    image: 'Depuis ce PC',
    news: 'Actualités',
    event: 'Événements',
};

/** Fenêtre de choix. Renvoie une liste de { kind, id, path }, ou null. folder : on choisit un dossier et non des fichiers. */
function choose({ kinds, only, single, folder, video, title })
{
    return new Promise((done) =>
    {
        const d = $('question');
        const grid = el('div', { className: 'grille' });
        const bar = el('div', { className: 'barre-choix' });
        const picks = [];

        let kind = kinds[0];
        let text = '';
        let at = null;
        let result = null;

        const same = (a, b) => a.kind === b.kind && a.id === b.id && a.path === b.path;

        const ok = btn(
            'Ajouter',
            () =>
            {
                result = picks;
                d.close();
            },
            true,
        );

        const finish = (l) =>
        {
            result = l;
            d.close();
        };

        function toggle(item)
        {
            if (single)
            {
                return finish([item]);
            }

            const i = picks.findIndex((p) => same(p, item));

            if (i < 0)
            {
                picks.push(item);
            }
            else
            {
                picks.splice(i, 1);
            }

            marks();
        }

        function marks()
        {
            for (const c of grid.children)
            {
                if (c.item)
                {
                    const n = picks.findIndex((p) => same(p, c.item));
                    c.setAttribute('aria-pressed', String(n >= 0));
                    c.querySelector('.n')?.remove();

                    if (n >= 0)
                    {
                        c.append(el('span', { className: 'n', textContent: n + 1 }));
                    }
                }
            }

            if (picks.length)
            {
                ok.textContent = `Ajouter ${plural(picks.length, 'élément', 'éléments')}`;
            }
            else
            {
                ok.textContent = 'Ajouter';
            }

            ok.disabled = !picks.length;
        }

        function card(label, src, d_, item, run)
        {
            const frame_ = el(
                'span',
                { className: 'cadre' },
                src ? el('img', { src, alt: '', loading: 'lazy' }) : icon(d_),
            );

            const c = el('button', { type: 'button', onclick: run || (() => toggle(item)) }, frame_, label);

            frame_
                .querySelector('img')
                ?.addEventListener('error', () => frame_.replaceChildren(icon(d_)), { once: true });

            if (item)
            {
                c.item = item;
            }

            return c;
        }

        const empty = (t, ...more) => el('p', {}, t, ...more);
        const has = (t) => t.toLowerCase().includes(text.toLowerCase());
        let asked = 0;

        async function show()
        {
            const n = ++asked;

            let list = [];
            let head = [];

            const search = ['game', 'emulator', 'news', 'event'].includes(kind) || (kind === 'file' && at);

            if (kind === 'game')
            {
                list = catalog.games
                    .filter(
                        (g) =>
                            (has(g.title) || has(g.platform)) &&
                            (!video || g.hasVideo) &&
                            (only !== 'image' || backdropUrl(g)),
                    )
                    .slice(0, 300)
                    .map((g) =>
                        card(
                            g.title,
                            only === 'image' ? backdropUrl(g) : g.hasCover && coverUrl(g),
                            KINDS.games.icon,
                            { kind, id: g.id },
                        ),
                    );
            }

            if (kind === 'emulator')
            {
                list = catalog.emulators
                    .filter((e) => has(e.title))
                    .map((e) => card(e.title, null, KINDS.emulators.icon, { kind, id: e.id }));
            }

            if (kind === 'news' || kind === 'event')
            {
                list = server.articles
                    .filter((a) => a.kind === kind && has(a.title))
                    .map((a) =>
                        card(a.title, null, KINDS[kind === 'news' ? 'news' : 'events'].icon, {
                            kind,
                            id: a.id,
                        }),
                    );
            }

            if (kind === 'share')
            {
                list = shares.map((s) => card(s.name, null, KINDS.shares.icon, { kind, id: s.id }));
            }

            if (kind === 'image')
            {
                head = [
                    btn(
                        single ? 'Parcourir ce PC' : 'Parcourir ce PC, plusieurs images possibles',
                        guard(async () =>
                        {
                            const files = await pickFiles('image/*', !single);

                            if (!files.length)
                            {
                                return;
                            }

                            grid.replaceChildren(empty('Envoi en cours…'));

                            try
                            {
                                for (const f of files)
                                {
                                    const i = { kind: 'image', id: (await sendImage(f)).slice(3) };

                                    if (single)
                                    {
                                        return finish([i]);
                                    }

                                    picks.push(i);
                                }
                            }
                            finally
                            {
                                if (d.open)
                                {
                                    await show();
                                }
                            }
                        }),
                        true,
                    ),
                ];

                list = picks
                    .filter((p) => p.kind === 'image')
                    .map((p) =>
                        card('Image envoyée', `/api/vitrine/images/${p.id}?v=1&w=320`, KINDS.photos.icon, p),
                    );
            }

            if (kind === 'file')
            {
                const link = (name, to) =>
                    el('button', {
                        type: 'button',
                        textContent: name,
                        onclick: () =>
                        {
                            at = to;
                            text = '';
                            draw();
                        },
                    });

                if (!at)
                {
                    list = shares.map((s) =>
                        card(s.name, null, KINDS.shares.icon, null, () =>
                        {
                            at = { id: s.id, path: '' };
                            draw();
                        }),
                    );
                }
                else
                {
                    const f = await api(`/shares/${at.id}/items?path=${encodeURIComponent(at.path)}`);

                    if (n !== asked)
                    {
                        return;
                    }

                    const parts = at.path.split('/').filter(Boolean);

                    head = [
                        el(
                            'div',
                            { className: 'fil', style: 'flex:1 1 100%' },
                            link('Dossiers partagés', null),
                            '/',
                            link(f.share.name, { id: at.id, path: '' }),
                            parts.flatMap((p, i) => [
                                '/',
                                link(p, { id: at.id, path: parts.slice(0, i + 1).join('/') }),
                            ]),
                            folder
                                ? btn(
                                    'Choisir ce dossier',
                                    () => finish([{ kind: 'file', id: at.id, path: at.path }]),
                                    true,
                                )
                                : f.share.canWrite &&
                                      btn(
                                          'Déposer des fichiers ici',
                                          guard(async () =>
                                          {
                                              let typesAcceptes;

                                              if (only === 'image')
                                              {
                                                  typesAcceptes = 'image/*';
                                              }
                                              else if (only === 'video')
                                              {
                                                  typesAcceptes = 'video/*';
                                              }
                                              else
                                              {
                                                  typesAcceptes = '';
                                              }

                                              const files = await pickFiles(typesAcceptes, true);

                                              for (const [i, x] of files.entries())
                                              {
                                                  grid.replaceChildren(
                                                      empty(
                                                          `Envoi de ${x.name} (${i + 1} sur ${files.length})…`,
                                                      ),
                                                  );

                                                  await api(
                                                      `/shares/${at.id}/file?path=${encodeURIComponent(at.path)}&name=${encodeURIComponent(x.name)}`,
                                                      'PUT',
                                                      x,
                                                  );
                                              }

                                              if (files.length)
                                              {
                                                  await show();
                                              }
                                          }),
                                      ),
                        ),
                    ];

                    list = f.items
                        .filter(
                            (i) =>
                                has(i.name) &&
                                (i.type === 'folder' || (!folder && (!only || i.type === only))),
                        )
                        .map((i) =>
                        {
                            let icone;

                            if (i.type === 'folder')
                            {
                                icone = KINDS.shares.icon;
                            }
                            else if (i.type === 'video')
                            {
                                icone = KINDS.videos.icon;
                            }
                            else
                            {
                                icone = KINDS.files.icon;
                            }

                            return card(
                                i.title || i.name,
                                i.hasThumb && thumbUrl(at.id, i, 320),
                                icone,
                                i.type === 'folder' ? null : { kind, id: at.id, path: i.path },
                                i.type === 'folder'
                                    ? () =>
                                    {
                                        at = { id: at.id, path: i.path };
                                        draw();
                                    }
                                    : null,
                            );
                        });
                }
            }

            if (n !== asked)
            {
                return;
            }

            bar.replaceChildren(...head, ...(search ? [q] : []));

            let none;

            if (kind === 'image')
            {
                none = empty('Choisissez des images sur ce PC.');
            }
            else if ((kind === 'file' && !at) || kind === 'share')
            {
                none = empty(
                    'Aucun dossier partagé. Ajoutez-en un dans le backoffice, page « Dossiers et fichiers partagés ».',
                );
            }
            else
            {
                none = empty(video && kind === 'game' ? "Aucun jeu n'a de vidéo." : 'Rien à choisir ici.');
            }

            grid.replaceChildren(...(list.length ? list : [none]));
            marks();
        }

        const q = el('input', {
            type: 'search',
            placeholder: 'Rechercher',
            ariaLabel: 'Rechercher',
            oninput: () =>
            {
                text = q.value;
                show();
            },
        });

        const draw = guard(() =>
        {
            q.value = text;
            return show();
        });

        const tabs =
            kinds.length > 1 &&
            el(
                'div',
                { className: 'onglets' },
                kinds.map((k) =>
                {
                    const b = el('button', {
                        type: 'button',
                        textContent: CHOICES[k],
                        onclick: () =>
                        {
                            kind = k;
                            at = null;
                            text = '';

                            for (const x of tabs.children)
                            {
                                x.setAttribute('aria-pressed', String(x === b));
                            }

                            draw();
                        },
                    });

                    b.setAttribute('aria-pressed', String(k === kind));
                    return b;
                }),
            );

        d.className = 'ask choisir';
        d.setAttribute('aria-label', title);
        d.onclick = null;

        d.replaceChildren(
            el('h2', { textContent: title }),
            ...(tabs ? [tabs] : []),
            bar,
            grid,
            el(
                'div',
                { className: 'actions' },
                !single && !folder && ok,
                btn('Annuler', () => d.close()),
            ),
        );

        // La fenêtre d'un article peut être dessous : elle est remise en place par l'appelant.
        d.onclose = () =>
        {
            d.className = 'ask';
            done(result);
        };

        d.showModal();
        draw();
    });
}

/** Destination d'un bouton ou d'une annonce. Jamais une adresse internet : tout reste dans le launcher. */
function chooseLink()
{
    return new Promise((done) =>
    {
        const d = $('question');
        let next = null;

        const pickOne = (kinds, f, title) =>
            btn(title, () =>
            {
                next = async () =>
                {
                    const [i] = (await choose({ kinds, single: true, title })) || [];
                    return i ? f(i) : null;
                };

                d.close();
            });

        const platforms = el(
            'select',
            {},
            [
                ['', 'Une console…'],
                ...[...new Set(catalog.games.map((g) => g.platform))].map((p) => [p, p]),
            ].map(([v, t]) => el('option', { value: v, textContent: t })),
        );

        const pages = el(
            'select',
            {},
            [['', 'Une page du launcher…'], ...Object.entries(PAGES_)].map(([v, t]) =>
                el('option', { value: v, textContent: t }),
            ),
        );

        platforms.onchange = () =>
        {
            next = async () => 'platform:' + platforms.value;
            d.close();
        };

        pages.onchange = () =>
        {
            next = async () => 'page:' + pages.value;
            d.close();
        };

        d.className = 'ask';
        d.setAttribute('aria-label', 'Choisir un lien');
        d.onclick = null;

        d.replaceChildren(
            el('h2', { textContent: 'Au clic, ouvrir' }),
            el(
                'div',
                { className: 'reglages' },
                el(
                    'div',
                    { className: 'actions' },
                    pickOne(['game'], (i) => 'game:' + i.id, 'Un jeu'),
                    pickOne(['share'], (i) => 'share:' + i.id, 'Un dossier partagé'),
                    pickOne(['news', 'event'], (i) => 'article:' + i.id, 'Une annonce'),
                ),
                platforms,
                pages,
                btn('Annuler', () => d.close()),
            ),
        );

        d.onclose = async () => done(next ? await next() : null);
        d.showModal();
    });
}

// ---------- actualités et événements ----------
function articleForm(a, kind = a?.kind)
{
    const event = kind === 'event';

    const v = {
        title: '',
        text: '',
        image: '',
        link: '',
        button: '',
        pinned: false,
        date: null,
        end: null,
        ...a,
    };

    const d = $('question');

    const title = el('input', { value: v.title, maxLength: 100, required: true });
    const text = el('textarea', { value: v.text, maxLength: 8000, rows: 7 });
    const button = el('input', { value: v.button, maxLength: 40, placeholder: 'Ouvrir' });

    const date = el('input', { type: 'datetime-local', value: local(v.date || new Date()), required: true });
    const end = el('input', { type: 'datetime-local', value: local(v.end) });
    const extra = el('div', { className: 'reglages' });
    const error = el('p', { className: 'error' });

    const keep = () =>
    {
        [v.title, v.text, v.button, v.date, v.end] = [
            title.value,
            text.value,
            button.value,
            utc(date.value),
            utc(end.value),
        ];
    };

    // Le choix d'une image ou d'un lien occupe la même fenêtre : le formulaire revient ensuite.
    const again = (f) => (x) =>
    {
        keep();
        v[f] = x;
        open();
    };

    const wrap = (make) =>
    {
        const box_ = make();

        for (const b of box_.querySelectorAll('button'))
        {
            const run = b.onclick;

            b.onclick = async () =>
            {
                keep();
                await run();

                if (!d.classList.contains('article') || !d.open)
                {
                    open();
                }
            };
        }

        return box_;
    };

    const form = el(
        'form',
        {},
        field('Titre', title),
        field('Texte', text),
        el(
            'div',
            { className: 'deux-champs' },
            field(event ? 'Début' : 'Parution', date),
            event && field('Fin (facultative)', end),
        ),
        extra,
        error,
        el(
            'div',
            { className: 'actions' },
            el('button', { className: 'btn main', textContent: 'Enregistrer' }),
            a &&
                btn(
                    'Supprimer',
                    guard(async () =>
                    {
                        d.close();

                        if (!(await ask(`Supprimer « ${a.title} » ?`, 'Supprimer')))
                        {
                            return;
                        }

                        await api('/admin/articles/' + a.id, 'DELETE');
                        server.articles = server.articles.filter((x) => x.id !== a.id);
                        after('Annonce supprimée.');
                    }),
                ),
            btn('Annuler', () => d.close()),
        ),
    );

    const after = (message) =>
    {
        toast(message);
        renderLeft();
        renderPanel();
        refreshPreview(0);
    };

    form.onsubmit = async (ev) =>
    {
        ev.preventDefault();
        keep();
        error.textContent = '';

        try
        {
            const x = await api('/admin/articles' + (a ? '/' + a.id : ''), a ? 'PUT' : 'POST', {
                id: a?.id || '',
                kind,
                title: v.title,
                text: v.text,
                image: v.image,
                date: v.date,
                end: v.end,
                link: v.link,
                button: v.button,
                pinned: v.pinned,
            });

            server.articles = [...server.articles.filter((y) => y.id !== x.id), x].sort(
                (p, q) => new Date(q.date) - new Date(p.date),
            );

            d.close();
            after('Annonce enregistrée.');
        }
        catch (e)
        {
            error.textContent = e.message;
        }
    };

    function open()
    {
        extra.replaceChildren(
            wrap(() => imageField(v.image, again('image'))),
            wrap(() => linkField(v.link, again('link'))),
            v.link ? field('Texte du bouton', button) : '',
            check(
                event ? 'Garder en tête des événements' : 'Garder en tête des actualités',
                v.pinned,
                (e) => (v.pinned = e.target.checked),
            ),
        );

        d.className = 'ask article';
        d.setAttribute('aria-label', event ? 'Événement' : 'Actualité');
        d.onclick = null;
        d.onclose = null;

        let titre;

        if (a)
        {
            titre = a.title;
        }
        else if (event)
        {
            titre = 'Nouvel événement';
        }
        else
        {
            titre = 'Nouvelle actualité';
        }

        d.replaceChildren(el('h2', { textContent: titre }), form);

        if (!d.open)
        {
            d.showModal();
        }
    }

    open();
}

// ---------- démarrage ----------
document.addEventListener('keydown', (e) =>
{
    if ($('question').open || $('sheet').open)
    {
        return;
    }

    const typing = e.target.closest?.('input, textarea, select, [contenteditable]');

    if (e.ctrlKey && !typing && e.key.toLowerCase() === 'z')
    {
        e.preventDefault();
        e.shiftKey ? jump(future, past) : jump(past, future);
    }
    else if (e.ctrlKey && !typing && e.key.toLowerCase() === 'y')
    {
        e.preventDefault();
        jump(future, past);
    }
    else if (typing || !chosen || partKey(e))
    {
        return;
    }
    else if (e.key === 'Delete')
    {
        remove(chosen);
    }
    else if (e.key === 'Escape')
    {
        pick(null);
    }
    else if (e.altKey && (e.key === 'ArrowUp' || e.key === 'ArrowDown'))
    {
        e.preventDefault();
        move(chosen, blocks().findIndex((b) => b.id === chosen) + (e.key === 'ArrowUp' ? -1 : 1));
    }
});

(async () =>
{
    try
    {
        [info, me] = await Promise.all([api('/info'), api('/me')]);

        if (rankOf(me.role) < 3)
        {
            return signedOut();
        }

        const [a, c, s, p] = await Promise.all([
            api('/admin/vitrine'),
            api('/catalog').catch((e) =>
            {
                toast(e.message);
                return catalog;
            }),
            api('/shares'),
            api('/community'),
        ]);

        [catalog, shares, community] = [c, s, p];
        server = a;
        doc = { home: a.home, store: a.store };
        ranking = await api('/admin/trends?days=' + a.trends.days);
    }
    catch (e)
    {
        if (e.status === 401)
        {
            return signedOut();
        }

        $('shell').hidden = false;
        $('page').textContent = e.message;
        return;
    }

    $('shell').hidden = false;

    // Dans l'aperçu, un clic règle le bloc : il n'ouvre pas de lien.
    $('page').addEventListener(
        'click',
        (e) =>
        {
            if (e.target.closest('a'))
            {
                e.preventDefault();
            }
        },
        true,
    );

    $('scene').addEventListener('click', () => pick(null));
    new ResizeObserver(fitScene).observe($('scene'));
    fitScene();
    wireDrop();
    wireParts();
    renderBar();
    renderLeft();
    renderPanel();
    render();
    refreshPreview(0);

    // Les événements, les dossiers partagés et le classement changent sans que la page soit modifiée.
    setInterval(() =>
    {
        if (!document.hidden && !document.activeElement?.isContentEditable)
        {
            refreshPreview(0);
        }
    }, 30000);
})();
