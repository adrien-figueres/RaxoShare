'use strict';
/* Backoffice, page « Dossiers et fichiers partagés » : ajouter un dossier, parcourir, masquer ou supprimer définitivement.
   Tout est partagé d'office ; seul ce qui est masqué ou supprimé ici disparaît du launcher. */
const chosen = new Map(); // éléments cochés, par clé : { key, name, size, hidden }

let contentText = '';
let contentShow = 'all';
let chooseFrames = false;
let replaceFiles = false;

const TICK = 'M5 12.6l4.4 4.4L19 7.4';

const EYE =
    'M2.8 12S6.2 5.8 12 5.8 21.2 12 21.2 12 17.8 18.2 12 18.2 2.8 12 2.8 12zM12 14.8a2.8 2.8 0 1 0 0-5.6 2.8 2.8 0 0 0 0 5.6z';

const KEY = 'M8.4 15.6a4.4 4.4 0 1 0-4.4-4.4 4.4 4.4 0 0 0 4.4 4.4zM12.8 11.2h7.6v3.4M16.8 11.2v2.6';
const EYE_OFF = EYE + 'M4.4 19.6 19.6 4.4';
const SERVER_PLACES = ['launchbox', 'storage', 'captures', 'photos', 'backups'];

const rootOf = (share) => (PLACES[share.id] ? share.id : 'share:' + share.id);
const folderLink = (root, path = '') => `#/dossier/${root}/${encodeURIComponent(path)}`;
const contentThumb = (item) => `/api/admin/content/thumb?key=${encodeURIComponent(item.key)}&v=${item.stamp}`;

const danger = (button) =>
{
    button.classList.add('danger');
    return button;
};

// ---------- masquer et supprimer ----------
const hideItems = (keys, hidden) =>
    act(hidden ? 'Masqué. Plus personne ne le voit dans le launcher.' : 'De nouveau partagé.', async () =>
    {
        await api('/admin/content/hide', 'POST', { keys, hidden });
        chosen.clear();
    });

/** Barre des éléments cochés. refresh redessine la liste quand on ne choisit plus rien. */
function selectionBar(refresh)
{
    const bar = el('div', { className: 'barre-choix', hidden: true });
    bar.setAttribute('role', 'region');
    bar.setAttribute('aria-label', 'Éléments choisis');

    bar.show = () =>
    {
        const items = [...chosen.values()];
        const keys = [...chosen.keys()];

        const total = items.reduce((sum, x) => sum + x.size, 0);
        bar.hidden = !items.length;

        bar.replaceChildren(
            el('strong', { textContent: plural(items.length, 'élément choisi', 'éléments choisis') }),
            total > 0 ? el('span', { className: 'muted', textContent: size(total) }) : '',
            el(
                'div',
                { className: 'actions' },
                items.some((x) => !x.hidden) && btn('Masquer', hideItems(keys, true)),
                items.some((x) => x.hidden) && btn('Réafficher', hideItems(keys, false)),
                founder() &&
                    danger(
                        btn(
                            'Supprimer définitivement',
                            guard(() => deletion(keys, items)),
                        ),
                    ),
                btn('Ne rien choisir', () =>
                {
                    chosen.clear();
                    refresh();
                }),
            ),
        );
    };

    return bar;
}

function toggleChoice(item, card, bar)
{
    if (chosen.has(item.key))
    {
        chosen.delete(item.key);
    }
    else
    {
        chosen.set(item.key, item);
    }

    const on = chosen.has(item.key);
    card.classList.toggle('choisi', on);
    card.querySelector('.coche')?.setAttribute('aria-checked', String(on));
    bar.show();
}

/** Carte à cocher. open ouvre l'élément ; sans open, un clic coche. */
function choiceCard(item, visual, note, bar, { open, tools = [], warn } = {})
{
    const on = chosen.has(item.key);

    const tick = el(
        'button',
        { type: 'button', className: 'coche', ariaLabel: `Choisir ${item.name}` },
        icon(TICK),
    );

    tick.setAttribute('role', 'checkbox');
    tick.setAttribute('aria-checked', String(on));

    const card = el('div', {
        className: 'objet a-choisir' + (on ? ' choisi' : '') + (item.hidden ? ' eteint' : ''),
    });

    const pick = () => toggleChoice(item, card, bar);
    tick.onclick = pick;

    const label = open ? `Ouvrir ${item.name}` : item.name;

    card.append(
        tick,
        el(
            'button',
            {
                type: 'button',
                className: 'ouvre',
                onclick: open || pick,
                tabIndex: open ? 0 : -1,
                ariaLabel: label,
                title: item.name,
            },
            el('span', { className: 'socle' }, visual),
            el('strong', { textContent: item.name }),
        ),
        el('small', {
            textContent: item.hidden ? 'Masqué' : note,
            className: item.hidden || warn ? 'attention' : '',
        }),
        el('div', { className: 'gere' }, tools),
    );

    return card;
}

const toolButton = (path, label, onclick) =>
    el('button', { type: 'button', title: label, ariaLabel: label, onclick }, icon(path));

/** Masquer et supprimer, sur chaque carte. */
const contentTools = (item) => [
    !item.parent &&
        toolButton(
            item.hidden ? EYE_OFF : EYE,
            `${item.hidden ? 'Réafficher' : 'Masquer'} ${item.name}`,
            hideItems([item.key], !item.hidden),
        ),
    founder() &&
        toolButton(
            ICONS.bin,
            `Supprimer définitivement ${item.name}`,
            guard(() => deletion([item.key], [item])),
        ),
];

/** Grandes listes : par paquets, pour rester fluide. */
function pagedGrid(items, make, low)
{
    const grid = el('div', { className: 'etagere' + (low ? ' basse' : '') });
    let shown = 0;
    const more = btn('Afficher la suite', () => add());

    const add = () =>
    {
        grid.append(...items.slice(shown, shown + 120).map(make));
        shown += 120;
        more.hidden = shown >= items.length;
    };

    add();
    return el('div', { className: 'form' }, grid, el('div', { className: 'actions' }, more));
}

const matching = (items) =>
{
    const text = contentText.trim().toLowerCase();
    return items.filter(
        (x) =>
            (contentShow === 'all' || (contentShow === 'hidden') === x.hidden) &&
            x.name.toLowerCase().includes(text),
    );
};

const nothing = (message) =>
    el('p', {
        className: 'empty',
        textContent: contentText || contentShow !== 'all' ? 'Rien ne correspond.' : message,
    });

/** Recherche et filtre des éléments masqués. */
function listFilters(items, refresh)
{
    const hidden = items.filter((x) => x.hidden).length;

    const search = el('input', {
        type: 'search',
        placeholder: 'Rechercher',
        ariaLabel: 'Rechercher',
        value: contentText,
        oninput: () =>
        {
            contentText = search.value;
            refresh();
        },
    });

    const choices = [
        ['all', 'Tout'],
        ['shown', 'Partagés'],
        ['hidden', `Masqués${hidden ? ` (${hidden})` : ''}`],
    ];

    const state = el(
        'select',
        {
            ariaLabel: 'Afficher',
            onchange: () =>
            {
                contentShow = state.value;
                refresh();
            },
        },
        choices.map(([value, textContent]) => el('option', { value, textContent })),
    );

    state.value = contentShow;
    return [search, state];
}

/** Une autre page ne garde ni les cases cochées, ni la recherche. */
function enterList(page)
{
    if (enterList.last === page)
    {
        return;
    }

    enterList.last = page;
    chosen.clear();
    contentText = '';
}

// ---------- page principale ----------
async function foldersPage(view = '')
{
    enterList('dossiers/' + view);

    const tab = (id, name) =>
    {
        const link = el('a', {
            className: 'btn' + (view === id ? ' main' : ''),
            href: '#/dossiers' + (id && '/' + id),
            textContent: name,
        });

        if (view === id)
        {
            link.setAttribute('aria-current', 'page');
        }

        return link;
    };

    let content;

    if (view === 'jeux')
    {
        content = await gamesView();
    }
    else if (view === 'emulateurs')
    {
        content = await emulatorsView();
    }
    else
    {
        content = await foldersView();
    }

    return [
        el('h1', { textContent: 'Dossiers et fichiers partagés' }),
        el('p', {
            className: 'muted',
            textContent:
                'Les dossiers de RaxoShare alimentent le launcher. Les dossiers partagés sont les vôtres, avec leurs droits et leurs limites. Pour retirer un élément, masquez-le ou supprimez-le.',
        }),
        locked(),
        el(
            'div',
            { className: 'chips' },
            tab('', 'Dossiers'),
            tab('jeux', 'Tous les jeux et roms'),
            tab('emulateurs', 'Tous les émulateurs'),
        ),
        ...content,
    ];
}

async function foldersView()
{
    const [shares, places, mine, games] = await Promise.all([
        api('/admin/shares'),
        api('/admin/places'),
        api('/shares'),
        api('/admin/games'),
    ]);

    // Le serveur compte encore les fichiers, ou cherche des jeux : la page se complète seule.
    if (games.scanning || shares.some((s) => s.files < 0 && !s.problem))
    {
        setTimeout(() =>
        {
            if (location.hash === '#/dossiers' && !$('question').open)
            {
                route(true);
            }
        }, 2500);
    }

    const covers = games.games
        .filter((g) => !g.hidden)
        .slice(0, 3)
        .map((g) => gameCover(g, 1));

    const previews = (share) =>
        share.id === 'games' ? covers : previewsOf(mine.find((x) => x.id === share.id) || {});

    const server = places.filter(
        (p) => SERVER_PLACES.includes(p.id) || (p.path && !shares.some((s) => s.id === p.id)),
    );

    const cards = (list) =>
        el(
            'div',
            { className: 'repertoires' },
            list.map((s) =>
                folderCard(
                    s,
                    places.find((p) => p.id === s.id),
                    previews(s),
                ),
            ),
        );

    const added = shares.filter((s) => !s.library);

    return [
        el(
            'section',
            { className: 'groupe-dossiers' },
            el(
                'header',
                {},
                el('h2', { textContent: 'Dossiers partagés' }),
                founder() && btn('Ajouter un dossier', () => shareForm(), true),
            ),
            el('p', {
                className: 'muted',
                textContent:
                    'Vos dossiers, comme sur un NAS. Chacun a ses droits par rôle ou par compte, jusque dans ses sous-dossiers, et ses limites d’envoi.',
            }),
            added.length
                ? cards(added)
                : el('p', { className: 'empty', textContent: 'Aucun dossier ajouté pour l’instant.' }),
        ),
        el(
            'section',
            { className: 'groupe-dossiers' },
            el('h2', { textContent: 'Dossiers de RaxoShare' }),
            el('p', {
                className: 'muted',
                textContent:
                    'Jeux, émulateurs, images, vidéos et notices de la bibliothèque. Le launcher en a besoin : ils ne se retirent pas, mais leur emplacement et leur accès se règlent.',
            }),
            cards(shares.filter((s) => s.library)),
        ),
        el(
            'section',
            {},
            el('h2', { textContent: 'Dossiers du serveur' }),
            el('p', {
                className: 'muted',
                textContent:
                    'Utiles à RaxoShare. Leur contenu ne se parcourt pas : ils contiennent les fiches de LaunchBox, les données des membres et les sauvegardes.',
            }),
            el('br'),
            el('div', { className: 'lieux' }, server.map(placeRow)),
        ),
    ];
}

/** Qui peut ouvrir ce dossier et y ajouter des fichiers, en une phrase. */
function accessText(share)
{
    const who = (role) => WHO.find((w) => w[0] === role)?.[1].toLowerCase();

    if (share.detailed)
    {
        return 'Droits détaillés, par rôle et par compte.';
    }

    if (share.write)
    {
        return `Ouvert à : ${who(share.read)}. Ajout de fichiers : ${who(share.write)}.`;
    }

    return `Ouvert à : ${who(share.read)}. Lecture seule.`;
}

function folderCard(share, place, previews)
{
    const target = folderLink(rootOf(share));
    const problem = place?.problem || share.problem;

    let count;

    if (share.files < 0)
    {
        count = 'Calcul de la taille…';
    }
    else
    {
        count = `${plural(share.files, 'fichier', 'fichiers')}, ${size(share.size)}`;
    }

    const decor = el(
        'button',
        {
            type: 'button',
            className: 'decor',
            ariaLabel: `Ouvrir ${share.name}`,
            disabled: !!problem,
            onclick: () => (location.hash = target),
        },
        shareDecor(share, ['files', 'music'].includes(share.kind) ? [] : previews),
    );

    const card = el(
        'article',
        { className: 'repertoire' },
        decor,
        el(
            'div',
            { className: 'txt' },
            el('h3', { textContent: share.name }),
            share.description && el('p', { textContent: share.description }),
            problem
                ? el('span', { className: 'bad', textContent: problem })
                : el('small', { textContent: count }),
            share.player &&
                el('small', { textContent: `Émulateur : ${share.player === 'mame' ? 'MAME' : 'DOSBox'}` }),
            el('small', { textContent: accessText(share) }),
            share.folders > 0 &&
                el('small', {
                    textContent: `Droits à part : ${plural(share.folders, 'sous-dossier', 'sous-dossiers')}.`,
                }),
            share.limits &&
                limitsText(share.limits) &&
                el('small', { textContent: `Limites : ${limitsText(share.limits)}.` }),
            share.diskProblem && el('span', { className: 'attention', textContent: share.diskProblem }),
            el('code', { textContent: share.path }),
            el(
                'div',
                { className: 'actions' },
                !problem && el('a', { className: 'btn main', href: target, textContent: 'Ouvrir' }),
                founder() &&
                    !share.library &&
                    !problem &&
                    btn(
                        'Droits',
                        guard(() => rightsDialog(share)),
                    ),
                founder() && !share.library && btn('Limites', () => limitsDialog(share)),
                founder() && btn('Modifier', () => shareForm(share, place)),
                founder() && (!place || !place.default) && btn('Ne plus partager', stopSharing(share, place)),
            ),
        ),
    );

    card.style.setProperty('--teinte', KINDS3D[share.kind][3]);
    return card;
}

const stopSharing = (share, place) =>
    act(
        "Ce dossier n'est plus partagé.",
        () =>
        {
            if (place)
            {
                return api('/admin/places/' + place.id, 'PUT', { path: null });
            }

            return api('/admin/shares/' + share.id, 'DELETE');
        },
        `Ne plus partager ${share.name} ? Les fichiers restent sur le disque, dans le même dossier.`,
    );

/** Change le dossier d'un emplacement ; path vaut null pour revenir à celui d'origine. */
async function movePlace(id, path)
{
    await api('/admin/places/' + id, 'PUT', { path });
    toast('Dossier enregistré.');
    await route(true);
}

function placeRow(place)
{
    const [name, help, path] = PLACES[place.id];

    let status;

    if (place.problem)
    {
        status = el('span', { className: 'bad', textContent: place.problem });
    }
    else
    {
        status = el('span', {
            className: place.path ? 'on' : 'muted',
            textContent: place.path ? 'Accessible' : 'Non utilisé',
        });
    }

    const change = guard(async () =>
    {
        const chosenPath = await pickFolder(name, place.path);

        if (chosenPath)
        {
            await movePlace(place.id, chosenPath);
        }
    });

    return el(
        'article',
        { className: 'lieu' },
        el('span', { className: 'ico-rond' }, icon(path)),
        el(
            'div',
            {},
            el('h3', { textContent: name }),
            el('p', { textContent: help }),
            place.path && el('code', { textContent: place.path }),
            status,
        ),
        founder()
            ? el(
                'div',
                { className: 'actions' },
                btn('Changer', change, !!place.problem),
                place.custom &&
                      btn(
                          "Revenir à l'origine",
                          guard(() => movePlace(place.id, null)),
                      ),
            )
            : el('span'),
    );
}

// ---------- tous les jeux, tous les émulateurs ----------
async function gamesView()
{
    const [data, pc] = await Promise.all([api('/admin/content'), api('/admin/games')]);

    const items = data.games.map((g) => ({
        key: g.key,
        name: g.title,
        size: g.size,
        hidden: g.hidden,
        game: g,
        pc: pc.games.find((x) => x.id === g.id),
    }));

    const list = el('div');
    const bar = selectionBar(() => show());

    const card = (x) =>
        choiceCard(
            x,
            gameBox(x.name, x.game.hasCover ? '/api/admin/content/cover/' + x.game.id : '', x.pc && pc.flat),
            x.pc?.locked ? 'Montré, non distribué' : size(x.size),
            bar,
            {
                warn: x.pc?.locked,
                tools: [
                    x.pc && toolButton(ICONS.pen, `Corriger ${x.name}`, () => editGame(x.pc, pc)),
                    ...contentTools(x),
                ],
            },
        );

    const platform = (name, here) =>
    {
        const all = here.every((x) => chosen.has(x.key));

        const pickAll = () =>
        {
            here.forEach((x) => (all ? chosen.delete(x.key) : chosen.set(x.key, x)));
            show();
        };

        return el(
            'section',
            {},
            el(
                'header',
                { className: 'titre-console' },
                el('h2', { textContent: name }),
                btn(all ? 'Ne plus choisir' : `Tout choisir (${here.length})`, pickAll),
            ),
            pagedGrid(here, card),
        );
    };

    const show = () =>
    {
        const found = matching(items);
        const names = [...new Set(found.map((x) => x.game.platform))];

        list.replaceChildren(
            found.length
                ? el(
                    'div',
                    { className: 'form' },
                    names.map((name) =>
                        platform(
                            name,
                            found.filter((x) => x.game.platform === name),
                        ),
                    ),
                )
                : nothing('Aucun jeu.'),
        );

        bar.show();
    };

    show();
    return [
        el(
            'div',
            { className: 'outils' },
            listFilters(items, show),
            el('a', { className: 'btn', href: '#/external', textContent: 'Chercher les jaquettes' }),
        ),
        list,
        bar,
    ];
}

async function emulatorsView()
{
    const data = await api('/admin/content');

    const items = data.emulators.map((e) => ({
        key: e.key,
        name: e.title,
        size: e.size,
        hidden: e.hidden,
        games: e.games,
    }));

    const list = el('div');
    const bar = selectionBar(() => show());

    const card = (x) =>
        choiceCard(x, object3d('box', x.name), `${size(x.size)}, ${plural(x.games, 'jeu', 'jeux')}`, bar, {
            tools: contentTools(x),
        });

    const show = () =>
    {
        const found = matching(items);
        list.replaceChildren(found.length ? pagedGrid(found, card) : nothing('Aucun émulateur.'));
        bar.show();
    };

    show();
    return [el('div', { className: 'outils' }, listFilters(items, show)), list, bar];
}

/** Boîtier d'un jeu, en relief ou à plat. */
function gameBox(title, src, flat)
{
    const box = object3d('box', title, src);
    box.classList.toggle('plat', !!flat);
    return box;
}

// ---------- contenu d'un dossier ----------
async function folderPage(root, encoded = '')
{
    enterList(`dossier/${root}/${encoded}`);

    const path = decodeURIComponent(encoded);
    const parts = path ? path.split('/') : [];

    const [folder, pc] = await Promise.all([
        api(`/admin/content/folder?root=${encodeURIComponent(root)}&path=${encodeURIComponent(path)}`),
        api('/admin/games'),
    ]);

    const share = {
        id: folder.root.share,
        kind: folder.root.kind,
        look: folder.root.look,
        player: folder.root.player,
        name: folder.root.name,
    };

    // Le serveur donne les droits exacts dans ce dossier, et refait le contrôle à chaque action.
    const rights = folder.root.rights || {};
    const canWrite = !!rights.createFiles;
    const ownFolder = founder() && root.startsWith('share:');

    const items = folder.items.map((x) => ({
        ...x,
        file: x.name,
        name: stemOf(x),
        pc: pc.games.find((g) => g.id === x.game),
    }));

    // Les jeux d'un dossier récent apparaissent dès que le serveur les a reconnus.
    if (share.kind === 'games' && pc.scanning)
    {
        const here = location.hash;

        setTimeout(() =>
        {
            if (location.hash === here && !$('question').open && !$('sheet').open && !chosen.size)
            {
                route(true);
            }
        }, 2500);
    }

    const list = el('div', { className: 'depot form' });
    const busy = el('div', { className: 'panel envoi', hidden: true });

    const bar = selectionBar(() => show());
    const ctx = { root, share, rights, ownFolder, pc, bar };

    const show = () =>
    {
        const found = matching(items);
        const film = share.look === 'film' ? found.filter((x) => x.type === 'image') : [];
        const rest = found.filter((x) => !film.includes(x));

        const low = rest.every((x) => ['binder', 'cd', 'tape', 'photo'].includes(itemLook(share, x)));

        list.replaceChildren(
            ...[
                rest.length > 0 && pagedGrid(rest, (x) => itemCard(x, ctx), low),
                film.length > 0 && filmView(film, ctx),
                !found.length &&
                    nothing(
                        canWrite
                            ? 'Ce dossier est vide. Glissez-y des fichiers ou des dossiers, ou utilisez les boutons ci-dessus.'
                            : 'Ce dossier est vide.',
                    ),
            ].filter(Boolean),
        );

        bar.show();
    };

    show();

    if (canWrite)
    {
        acceptDrops(list, (dropped) => upload(share, path, dropped, busy, replaceFiles));
    }

    const crumb = (name, target) => el('a', { href: folderLink(root, target), textContent: name });
    return [
        el('h1', { textContent: share.name }),
        el(
            'div',
            { className: 'outils' },
            el(
                'nav',
                { className: 'fil', ariaLabel: 'Dossiers' },
                el('a', { href: '#/dossiers', textContent: 'Dossiers partagés' }),
                crumb(share.name, ''),
                parts.map((name, i) => crumb(name, parts.slice(0, i + 1).join('/'))),
            ),
            ownFolder && btn(path ? 'Droits de ce dossier' : 'Droits', guard(() => rightsDialog(share, path))),
            writeButtons(share, path, busy, rights),
        ),
        busy,
        el(
            'div',
            { className: 'outils' },
            listFilters(items, show),
            share.look === 'film' &&
                items.some((x) => x.type === 'image') &&
                check('Cocher les photos au clic', chooseFrames, (e) =>
                {
                    chooseFrames = e.target.checked;
                }),
            canWrite &&
                rights.editFiles &&
                check('Remplacer les fichiers du même nom', replaceFiles, (e) =>
                {
                    replaceFiles = e.target.checked;
                }),
            share.kind === 'games' && !share.player && gameButtons(pc),
        ),
        folder.root.problem && el('p', { className: 'attention', textContent: folder.root.problem }),
        items[0]?.parent &&
            el('p', {
                className: 'attention',
                textContent: "Tout ce dossier est masqué, parce que lui-même ou un dossier au-dessus l'est.",
            }),
        folder.truncated &&
            el('p', { className: 'muted', textContent: 'Seuls les 3 000 premiers éléments sont affichés.' }),
        list,
        bar,
    ];
}

const itemLook = (share, item) => (item.pc ? 'box' : lookOf(share, item));

function openItem(item, { root, share })
{
    if (item.type === 'folder')
    {
        location.hash = folderLink(root, item.path);
    }
    else if (item.hidden)
    {
        toast("Cet élément est masqué. Réaffichez-le pour l'ouvrir.");
    }
    else if (share.id)
    {
        player(share, { ...item, name: item.file });
    }
}

function itemCard(item, ctx)
{
    const { share, pc, bar } = ctx;
    let cover;

    if (item.pc)
    {
        cover = gameCover(item.pc, 1);
    }
    else
    {
        cover = item.hasThumb ? contentThumb(item) : '';
    }

    const look = itemLook(share, item);

    let visual;

    if (look === 'box')
    {
        visual = gameBox(item.name, cover, item.pc && pc.flat);
    }
    else
    {
        visual = object3d(look, item.name, cover, extOf(item.file));
    }

    const folderNote = item.pc ? size(item.size) : 'Dossier';

    let note;

    if (item.pc?.locked)
    {
        note = 'Montré, non distribué';
    }
    else
    {
        note = [item.year, item.type === 'folder' ? folderNote : size(item.size)].filter(Boolean).join(', ');
    }

    return choiceCard(item, visual, note, bar, {
        open: () => openItem(item, ctx),
        warn: item.pc?.locked,
        tools: itemTools(item, ctx),
    });
}

function itemTools(item, { share, rights, ownFolder, pc })
{
    const isFolder = item.type === 'folder';
    const canRename = isFolder ? rights.editFolders : rights.editFiles;
    const canDelete = isFolder ? rights.deleteFolders : rights.deleteFiles;

    const remove = act(
        'Supprimé.',
        () => api(`/shares/${share.id}/item?path=${encodeURIComponent(item.path)}`, 'DELETE'),
        `Supprimer ${item.name} ? Il sera effacé du disque du serveur.`,
    );

    const open = share.id && !item.hidden;
    const visual = ['videos', 'games'].includes(share.kind) && item.type !== 'image';

    const download = () =>
        el(
            'a',
            {
                href: shareUrl(share.id, item.type === 'folder' ? 'zip' : 'file', item.path),
                download: '',
                title: 'Télécharger',
                ariaLabel: `Télécharger ${item.name}`,
            },
            icon(ICONS.down),
        );

    return [
        open && !item.pc?.locked && download(),
        item.pc
            ? toolButton(ICONS.pen, `Corriger ${item.name}`, () => editGame(item.pc, pc))
            : open &&
              canRename &&
              toolButton(ICONS.pen, `Renommer ${item.name}`, () => renameItem(share, item)),
        open &&
            visual &&
            !item.pc &&
            toolButton(ICONS.find, `Chercher un visuel pour ${item.name}`, () =>
                findVisual(visualTarget(share, item)),
            ),
        ownFolder &&
            isFolder &&
            toolButton(KEY, `Droits de ${item.name}`, guard(() => rightsDialog(share, item.path))),
        ...contentTools(item),
        // Un fondateur a déjà la suppression avec inventaire.
        !founder() && open && canDelete && toolButton(ICONS.bin, `Supprimer ${item.name}`, remove),
    ];
}

const renameItem = (share, item) =>
    formDialog(
        'Renommer',
        [['name', 'Nom', { value: item.file, maxLength: 150, required: true }]],
        'Renommer',
        act('Renommé.', (values) =>
            api(`/shares/${share.id}/rename?path=${encodeURIComponent(item.path)}`, 'POST', values),
        ),
    );

const visualTarget = (share, item) => ({
    key: `share:${share.id}/${item.path}`,
    title: item.name,
    kind: share.kind === 'videos' ? 'videos' : 'games',
    group: { mame: 'Arcade', dosbox: 'MS-DOS' }[share.player] || '',
    rom: share.player === 'mame' ? item.file.replace(/\.[^.]+$/, '') : '',
});

/** Pellicule : un clic ouvre la photo ou la coche, un clic droit montre ses actions. */
function filmView(items, ctx)
{
    const mark = (view, item) =>
    {
        view.classList.toggle('choisi', chosen.has(item.key));
        view.classList.toggle('eteint', item.hidden);
    };

    const click = (item, view) =>
    {
        if (!chooseFrames)
        {
            return openItem(item, ctx);
        }

        toggleChoice(item, view, ctx.bar);
    };

    const menu = (item) =>
    {
        const dialog = $('question');
        dialog.className = 'ask';
        dialog.onclose = null;

        dialog.onclick = (e) =>
        {
            if (e.target === dialog || e.target.closest('.gere'))
            {
                dialog.close();
            }
        };

        dialog.replaceChildren(
            el('h2', { textContent: item.file }),
            el('div', { className: 'gere' }, itemTools(item, ctx)),
            el(
                'div',
                { className: 'actions' },
                btn('Fermer', () => dialog.close()),
            ),
        );

        dialog.showModal();
    };

    return el(
        'div',
        { className: 'form' },
        el('p', {
            className: 'muted',
            textContent:
                'Clic droit sur une photo pour la télécharger, la renommer, la masquer ou la supprimer.',
        }),
        filmStrips(ctx.share, items, click, menu, contentThumb, mark),
    );
}

function writeButtons(share, path, busy, rights)
{
    const pick = (props, read) =>
    {
        const input = el('input', {
            type: 'file',
            ...props,
            onchange: () => input.files.length && upload(share, path, read(input.files), busy, replaceFiles),
        });

        input.click();
    };

    const create = act('Dossier créé.', (values) =>
        api(`/shares/${share.id}/folder?path=${encodeURIComponent(path)}`, 'POST', values),
    );

    return [
        rights.createFolders &&
            btn('Nouveau dossier', () =>
                formDialog(
                    'Nouveau dossier',
                    [['name', 'Nom', { maxLength: 150, required: true }]],
                    'Créer',
                    create,
                ),
            ),
        rights.createFiles &&
            rights.createFolders &&
            btn('Envoyer un dossier', () => pick({ webkitdirectory: true }, pickedFolder)),
        rights.createFiles &&
            btn('Envoyer des fichiers', () => pick({ multiple: true }, (files) => [...files]), true),
    ];
}

/** Apparence des boîtiers et recherche des jeux du dossier. */
function gameButtons(pc)
{
    const look = el(
        'select',
        { ariaLabel: 'Boîtiers dans le launcher', disabled: !founder() },
        [
            ['3d', 'Boîtiers en 3D'],
            ['2d', 'Boîtiers en 2D'],
        ].map(([value, textContent]) => el('option', { value, textContent })),
    );

    look.value = pc.flat ? '2d' : '3d';

    look.onchange = act('Apparence enregistrée.', () =>
        api('/admin/games', 'PUT', { flat: look.value === '2d' }),
    );

    return [
        look,
        btn(
            'Chercher les jeux',
            act('Liste des jeux à jour.', () => api('/admin/games/scan', 'POST')),
        ),
    ];
}

function acceptDrops(area, send)
{
    const hasFiles = (e) => [...(e.dataTransfer?.types || [])].includes('Files');

    area.ondragover = (e) =>
    {
        if (!hasFiles(e))
        {
            return;
        }

        e.preventDefault();
        area.classList.add('vise');
    };

    area.ondragleave = (e) =>
    {
        if (!area.contains(e.relatedTarget))
        {
            area.classList.remove('vise');
        }
    };

    area.ondrop = guard(async (e) =>
    {
        if (!hasFiles(e))
        {
            return;
        }

        e.preventDefault();
        area.classList.remove('vise');
        const dropped = await droppedFiles(e.dataTransfer.items);

        if (dropped.length)
        {
            send(dropped);
        }
        else
        {
            toast('Ce dossier est vide.');
        }
    });
}

/** Inventaire, puis confirmation écrite, puis avancement. */
async function deletion(keys, items)
{
    const d = $('question');
    const games = keys.some((k) => k.startsWith('game:'));

    let media = false;
    let plan;

    const body = el('div', { className: 'form' });
    const word = el('input', { autocomplete: 'off', ariaLabel: 'Mot de confirmation' });
    const error = el('p', { className: 'error' });

    const go = el('button', {
        className: 'btn danger',
        textContent: 'Supprimer définitivement',
        disabled: true,
    });

    const load = async () =>
    {
        body.replaceChildren(el('p', { className: 'muted', textContent: 'Inventaire en cours…' }));
        go.disabled = true;
        plan = null;

        try
        {
            plan = await api('/admin/content/plan', 'POST', { keys, media });
        }
        catch (e)
        {
            body.replaceChildren(el('p', { className: 'error', textContent: e.message }));
            return;
        }

        body.replaceChildren(
            ...[
                el(
                    'p',
                    { className: 'bilan' },
                    el('strong', {
                        textContent: `${plural(plan.files, 'fichier', 'fichiers')}, ${size(plan.size)}`,
                    }),
                    ' seront effacés du disque du serveur.',
                ),
                ...plan.warnings.map((w) => el('p', { className: 'attention', textContent: w })),
                plan.problem && el('p', { className: 'error', textContent: plan.problem }),
                el(
                    'details',
                    {},
                    el('summary', { textContent: 'Voir les fichiers' }),
                    el(
                        'ul',
                        { className: 'inventaire' },
                        plan.sample.map((f) => el('li', { textContent: f })),
                        plan.files > plan.sample.length &&
                            el('li', { textContent: `et ${plan.files - plan.sample.length} autres` }),
                    ),
                ),
            ].filter(Boolean),
        );

        check();
    };

    const check = () => (go.disabled = !plan || !!plan.problem || word.value.trim() !== 'SUPPRIMER');
    word.oninput = check;

    const form = el(
        'form',
        {
            onsubmit: async (e) =>
            {
                e.preventDefault();

                if (go.disabled)
                {
                    return;
                }

                go.disabled = true;
                error.textContent = '';

                try
                {
                    await api('/admin/content/delete', 'POST', {
                        token: plan.token,
                        confirm: word.value.trim(),
                    });
                }
                catch (x)
                {
                    error.textContent = x.message;
                    return;
                }

                const bar = el('progress', { max: plan.files || 1, value: 0, ariaLabel: 'Suppression' });
                const text = el('p', { textContent: 'Suppression en cours…' });

                form.replaceChildren(text, bar);
                let s;

                do
                {
                    await new Promise((r) => setTimeout(r, 500));
                    s = await api('/admin/content/status').catch(() => ({ running: true, done: bar.value }));
                    bar.value = s.done;
                } while (s.running);

                chosen.clear();
                await route(true);

                form.replaceChildren(
                    el('p', { textContent: `${size(s.freed)} libérés.` }),
                    s.failed.length
                        ? el(
                            'div',
                            {},
                            el('p', {
                                className: 'attention',
                                textContent: `${plural(s.failed.length, 'fichier n’a pas pu être effacé', 'fichiers n’ont pas pu être effacés')}. Ils sont peut-être ouverts, ou protégés.`,
                            }),
                            el(
                                'ul',
                                { className: 'inventaire' },
                                s.failed.slice(0, 20).map((f) => el('li', { textContent: f })),
                            ),
                        )
                        : '',
                    el(
                        'div',
                        { className: 'actions' },
                        btn('Fermer', () => d.close(), true),
                    ),
                );
            },
        },
        body,
        games &&
            el(
                'label',
                { className: 'check' },
                el('input', {
                    type: 'checkbox',
                    onchange: (e) =>
                    {
                        media = e.target.checked;
                        load();
                    },
                }),
                'Supprimer aussi leurs images, vidéos et notices',
            ),
        field('Écrivez SUPPRIMER pour confirmer', word),
        error,
        el(
            'div',
            { className: 'actions' },
            go,
            btn('Annuler', () => d.close()),
        ),
    );

    d.className = 'ask large';
    d.setAttribute('aria-label', 'Supprimer définitivement');
    d.onclose = null;
    d.onclick = null;

    d.replaceChildren(
        el('h2', {
            textContent:
                items.length === 1 ? `Supprimer ${items[0].name} ?` : `Supprimer ${items.length} éléments ?`,
        }),
        form,
    );

    d.showModal();
    await load();
    word.focus();
}
