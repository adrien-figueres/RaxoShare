'use strict';

/* Rendu des blocs de l'accueil et du Store dans l'éditeur. Il suit celui du launcher (PageBlocs.cs) : ce que l'on voit ici est ce que verront les membres. */
const SOURCES = {
    auto: 'Selon chaque personne',
    manual: 'Mon choix',
    new: 'Derniers ajouts',
    trends: 'Tendances',
    platform: 'Une console',
    genre: 'Un genre',
    emulator: 'Un émulateur',
    random: 'Au hasard, chaque jour',
    all: 'Tous',
    folder: "Le contenu d'un dossier",
    latest: 'Les plus récentes',
};

const STYLES = {
    boxes: 'Étagère',
    wide: 'Grandes cartes',
    deck: 'Présentoir',
    grid: 'Plusieurs étagères',
    cards: 'Cartes',
    list: 'Liste',
    row: 'Rangée',
    mosaic: 'Mosaïque',
    big: 'En grand',
    left: 'À gauche',
    center: 'Au centre',
};

/** items : éléments que l'on peut choisir ; full : toujours en pleine largeur ; max : nombre par défaut ; own : contenu propre à chaque membre. */
const KINDS = {
    hero: {
        name: 'À la une',
        group: 'Mettre en avant',
        help: 'Grand carrousel de jeux, images et annonces',
        icon: 'M3.6 5.4h16.8v10.2H3.6zM8 19.4h1M11.5 19.4h1M15 19.4h1',
        sources: ['auto', 'manual', 'new', 'trends'],
        items: ['game', 'image', 'news', 'event'],
        full: true,
        max: 6,
        untitled: true,
    },
    banner: {
        name: 'Bannière',
        group: 'Mettre en avant',
        help: 'Une image, des textes et des boutons',
        icon: 'M3.6 6h16.8v12H3.6zM7 11h6M7 14h3.4',
        styles: ['left', 'center'],
        banner: true,
    },
    news: {
        name: 'Actualités',
        group: 'Mettre en avant',
        help: 'Vos dernières annonces',
        icon: 'M4 5.4h12.6v13.2H5.6A1.6 1.6 0 0 1 4 17zM16.6 9H20v7.8a1.8 1.8 0 0 1-3.4 0M7 9h6.4M7 12.2h6.4M7 15.4h4',
        sources: ['latest', 'manual'],
        styles: ['cards', 'list'],
        items: ['news'],
        max: 6,
    },
    events: {
        name: 'Événements',
        group: 'Mettre en avant',
        help: 'Soirées et tournois, avec compte à rebours',
        icon: 'M4 6.4h16v13.2H4zM4 10.4h16M8 4v4M16 4v4M8 14h3',
        max: 4,
    },
    text: {
        name: 'Texte',
        group: 'Mettre en avant',
        help: 'Un titre et un paragraphe',
        icon: 'M5 6h14M5 10.4h14M5 14.8h9',
        styles: ['left', 'center'],
    },
    games: {
        name: 'Jeux',
        group: 'Jeux',
        help: 'Étagère, grandes cartes ou présentoir',
        icon: 'M7.4 8.4h9.2a4.4 4.4 0 0 1 4.3 5.3l-.6 2.7a2.2 2.2 0 0 1-3.8.9l-1.7-2H9.2l-1.7 2a2.2 2.2 0 0 1-3.8-.9l-.6-2.7a4.4 4.4 0 0 1 4.3-5.3zM8 10.6v3M6.5 12.1h3M15.6 12.1h.1',
        sources: ['new', 'trends', 'manual', 'platform', 'genre', 'emulator', 'random'],
        styles: ['boxes', 'wide', 'deck', 'grid'],
        items: ['game'],
        max: 14,
    },
    consoles: {
        name: 'Consoles',
        group: 'Jeux',
        help: 'Une carte par console',
        icon: 'M4 7h16v8H4zM9 19h6M12 15v4',
    },
    platforms: {
        name: 'Un rayon par console',
        group: 'Jeux',
        help: 'Chaque console sur son étagère',
        icon: 'M4 8h16M4 14h16M4 20h16M7 4v4M12 4v4M9 10v4M15 10v4M7 16v4M12 16v4',
        full: true,
        max: 20,
        untitled: true,
    },
    emulators: {
        name: 'Émulateurs',
        group: 'Jeux',
        help: 'Les émulateurs partagés et leurs jeux',
        icon: 'M5 4.6h14v10H5zM9 19.4h6M12 14.6v4.8M10 7.6l4 2-4 2z',
        sources: ['all', 'manual'],
        items: ['emulator'],
    },
    photos: {
        name: 'Photos',
        group: 'Fichiers',
        help: "Un dossier d'images, ou votre choix",
        icon: 'M4 5.4h16v13.2H4zM4 16l4.6-4.6 3.6 3.6 2.4-2.4L20 18M15.4 9.4h.1',
        sources: ['folder', 'manual'],
        styles: ['row', 'mosaic'],
        items: ['image', 'file'],
        only: 'image',
        max: 12,
    },
    videos: {
        name: 'Vidéos',
        group: 'Fichiers',
        help: 'Vos vidéos et les bandes-annonces',
        icon: 'M4 6h11v12H4zM15 10.4l5.4-3v9.2l-5.4-3',
        sources: ['manual', 'folder'],
        styles: ['row', 'big'],
        items: ['file', 'game'],
        only: 'video',
        max: 12,
    },
    files: {
        name: 'Fichiers',
        group: 'Fichiers',
        help: "Les fichiers d'un dossier partagé",
        icon: 'M6 3.6h8l4 4v12.8H6zM14 3.6v4h4',
        sources: ['folder', 'manual'],
        styles: ['cards', 'list'],
        items: ['file'],
        max: 12,
    },
    shares: {
        name: 'Dossiers partagés',
        group: 'Fichiers',
        help: 'Une carte par dossier partagé',
        icon: 'M3.4 7.4A1.8 1.8 0 0 1 5.2 5.6h4.2l2 2.4h7.4a1.8 1.8 0 0 1 1.8 1.8v7.4a1.8 1.8 0 0 1-1.8 1.8H5.2a1.8 1.8 0 0 1-1.8-1.8z',
        sources: ['all', 'manual'],
        items: ['share'],
    },
    resume: {
        name: 'Reprendre',
        group: 'Propre à chaque membre',
        help: 'Ses dernières parties',
        icon: 'M12 21a9 9 0 1 0-9-9M3 7.4V12h4.6M12 7.4V12l3 2',
        max: 10,
        own: 'Exemple : chaque membre voit ses propres parties.',
    },
    installed: {
        name: 'Sur ce PC',
        group: 'Propre à chaque membre',
        help: 'Les jeux installés chez lui',
        icon: 'M4 5h16v10.4H4zM9 19.4h6M9.4 10l2 2 3.6-3.8',
        own: 'Exemple : chaque membre voit les jeux installés sur son PC.',
    },
    online: {
        name: 'En ligne',
        group: 'Propre à chaque membre',
        help: 'Qui est là, et à quoi il joue',
        icon: 'M9 11a3.6 3.6 0 1 0 0-7.2A3.6 3.6 0 0 0 9 11zM2.6 20a6.4 6.4 0 0 1 12.8 0M16 4.2a3.4 3.4 0 0 1 0 6.4M18 14.4a6 6 0 0 1 3.4 5.6',
        max: 8,
    },
};

/** Titre proposé à la création d'un bloc. */
const FIRST_TITLES = {
    banner: 'Votre titre ici',
    news: 'Actualités',
    events: 'Événements',
    text: 'Un titre',
    games: 'Derniers ajouts',
    consoles: 'Par console',
    emulators: 'Émulateurs',
    resume: 'Reprendre',
    installed: 'Sur ce PC',
    online: 'En ligne maintenant',
    photos: 'Photos',
    videos: 'Vidéos',
    files: 'Fichiers',
    shares: 'Dossiers partagés',
};

// Les visuels de LaunchBox pèsent plusieurs Mo : l'éditeur, qui en montre des dizaines, prend leurs versions réduites.
Object.assign(artWidths, { cover: 640, logo: 640, spine: 320, back: 640, shot: 1600, background: 1600 });

let catalog = { games: [], emulators: [] };
let community = { online: [] };

const gameOf = (id) => catalog.games.find((g) => g.id === id);
const sized = (url, w) => url && url + '&w=' + w;

const cover = (src, w = 640) =>
    src ? el('img', { src: sized(src, w), alt: '', loading: 'lazy', draggable: false }) : null;

const PLAY = 'M8 5.4v13.2L19 12z';

function icon(d)
{
    const ns = 'http://www.w3.org/2000/svg';
    const s = document.createElementNS(ns, 'svg');
    const p = document.createElementNS(ns, 'path');

    s.setAttribute('viewBox', '0 0 24 24');
    s.setAttribute('aria-hidden', 'true');
    s.setAttribute('class', 'ico');
    p.setAttribute('d', d);
    s.append(p);
    return s;
}

const day = (d) => new Date(d).toLocaleDateString('fr-FR', { day: 'numeric', month: 'long' });
const hour = (d) => new Date(d).toLocaleTimeString('fr-FR', { hour: '2-digit', minute: '2-digit' });

/** « En cours », « Dans 3 jours »… Même calcul que VitrineBlocks.Countdown dans le launcher. */
function countdown(e)
{
    const now = Date.now();
    const start = new Date(e.date).getTime();
    const end = e.end ? new Date(e.end).getTime() : start + 864e5;
    const min = Math.floor((start - now) / 6e4);

    if (end <= now)
    {
        return 'Terminé';
    }

    if (start <= now)
    {
        return 'En cours';
    }

    if (min < 1)
    {
        return 'Dans un instant';
    }

    if (min < 60)
    {
        return `Dans ${min} min`;
    }

    if (min < 1440)
    {
        return `Dans ${Math.floor(min / 60)} h`;
    }

    return `Dans ${plural(Math.floor(min / 1440), 'jour', 'jours')}`;
}

const hello = () =>
    `${new Date().getHours() >= 5 && new Date().getHours() < 18 ? 'Bonjour' : 'Bonsoir'} ${me.name}`;

/** Grand carrousel : jeux, images, actualités et événements. */
const heroAt = new Map();

function hero(b, view)
{
    const slides = view.items
        .map((i) => ({ i, g: i.kind === 'game' ? gameOf(i.id) : null }))
        .filter((s) => s.g || s.i.kind !== 'game');

    if (!slides.length)
    {
        return null;
    }

    let at = Math.min(heroAt.get(b.id) || 0, slides.length - 1);

    const views = slides.map(() => el('div', { className: 'slide' }));
    const frame = el('div', { className: 'cadre-libre' });

    const thumbs = slides.map((s, k) =>
        el(
            'button',
            { type: 'button', className: 'thumb', ariaLabel: s.i.title || 'Image', onclick: () => show(k) },
            s.g ? box(s.g) : el('span', { className: 'vignette' }, cover(s.i.image, 320)),
            el('i'),
        ),
    );

    function show(k)
    {
        heroAt.set(b.id, (at = k));

        const v = views[at];
        const s = slides[at];

        if (!v.querySelector('.bg'))
        {
            v.prepend(s.g ? backdrop(s.g, false) : el('div', { className: 'bg' }, cover(s.i.image, 1600)));
        }

        views.forEach((x, n) =>
        {
            x.classList.toggle('now', n === at);
            x.inert = n !== at;
        });

        thumbs.forEach((t, n) => t.setAttribute('aria-current', String(n === at)));
        layParts(frame, b, s, slides.length > 1 && thumbs);
        ambiance(s.g);
    }

    const area = el('section', { className: 'stage paused' }, views, frame);
    area.style.height = (b.height || 700) + 'px';
    show(at);
    return area;
}

const line = (tiles, kind = '') => shelf('', tiles, null, kind);

const playable = (i, big) =>
    el(
        'span',
        { className: 'video' + (big ? ' large' : '') },
        cover(i.image, big ? 1600 : 640),
        el('span', { className: 'jouer' }, icon(PLAY)),
        el('strong', { textContent: i.title }),
    );

const HIGH = { film: 114, photo: 114, binder: 114, tape: 92, cd: 125, doc: 150, vhs: 188 };

function fileTile(i)
{
    const t = el(
        'span',
        { className: 'game' },
        el(
            'span',
            { className: 'rayon' },
            object3d(i.look, i.title, i.look === 'tape' ? null : sized(i.image, 320), extOf(i.path || '')),
        ),
        el('strong', { textContent: i.title }),
        el('small', { textContent: i.type === 'folder' ? 'Dossier' : size(i.size) }),
    );

    t.dataset.haut = HIGH[i.look] || 190;
    return t;
}

const newsCard = (i) =>
    el(
        'span',
        { className: 'annonce' },
        el('span', { className: 'img' }, cover(i.image)),
        el('small', { textContent: (i.pinned ? 'Épinglé, ' : '') + day(i.date) }),
        el('strong', { textContent: i.title }),
        i.text && el('p', { textContent: i.text }),
    );

const eventCard = (i) =>
    el(
        'span',
        { className: 'evenement' },
        cover(i.image),
        el(
            'span',
            { className: 'date' },
            el('b', { textContent: new Date(i.date).getDate() }),
            new Date(i.date).toLocaleDateString('fr-FR', { month: 'short' }).replace('.', ''),
        ),
        el(
            'span',
            {},
            el('em', { textContent: countdown(i) }),
            el('strong', { textContent: i.title }),
            el('small', { textContent: `${day(i.date)} à ${hour(i.date)}` }),
        ),
    );

const flat = (i, d, note) =>
    el(
        'span',
        { className: 'fichier' },
        i.image ? cover(i.image, 320) : icon(d),
        el('strong', { textContent: i.title }),
        el('small', { textContent: note }),
    );

function shareCard(i)
{
    const c = el(
        'span',
        { className: 'wide console' },
        el(
            'span',
            { className: 'txt' },
            el('strong', { textContent: i.title }),
            el('small', { textContent: plural(i.size, 'fichier', 'fichiers') }),
        ),
        el(
            'span',
            { className: 'eventail' },
            [0, 1, 2].map((k) =>
                object3d(i.look === 'film' ? 'photo' : i.look, i.title, k === 2 ? sized(i.image, 320) : null),
            ),
        ),
    );

    c.style.setProperty('--teinte', KINDS3D[i.type]?.[3] ?? 70);
    return c;
}

/** Contenu d'un bloc, sans son titre. null : rien à montrer. */
function blockBody(b, view)
{
    const items = view.items;

    const games = items
        .map((i) => ({ g: gameOf(i.id), i }))
        .filter((x) => x.g)
        .map((x) => ({ g: { ...x.g, title: x.i.title }, note: x.i.text }));

    const tiles = () => games.map((x) => tile(x.g, x.note || size(x.g.size)));

    switch (b.kind)
    {
        case 'hero':
            return hero(b, view);
        case 'games':
            if (!games.length)
            {
                return null;
            }

            if (b.style === 'deck' && games.length > 7)
            {
                return deck(
                    games.map((x) => x.g),
                    (g) => size(g.size),
                );
            }

            if (b.style === 'wide')
            {
                return line(
                    games.map((x) => wide(x.g, x.note)),
                    'wides',
                );
            }

            if (b.style === 'grid')
            {
                return fit(el('div', { className: 'games' }, tiles()));
            }

            return line(tiles());
        case 'consoles':
        case 'platforms': {
            const by = new Map();

            for (const g of catalog.games)
            {
                by.set(g.platform, [...(by.get(g.platform) || []), g]);
            }

            if (!by.size)
            {
                return null;
            }

            if (b.kind === 'consoles')
            {
                return line(
                    [...by].map(([p, l]) => consoleCard(p, l)),
                    'wides',
                );
            }

            return el(
                'div',
                { className: 'rayons' },
                [...by].map(([p, l]) =>
                    shelf(
                        p,
                        l.slice(0, b.limit || 20).map((g) => tile(g, size(g.size))),
                        el('span', { className: 'more', textContent: 'Tout voir' }),
                    ),
                ),
            );
        }
        case 'emulators':
            if (items.length)
            {
                return line(
                    items.map((i) =>
                    {
                        const list = catalog.games.filter((g) => g.emulatorId === i.id);
                        const c = consoleCard(i.title, list);

                        c.style.setProperty('--teinte', caseOf(list[0]?.platform)[2]);
                        return c;
                    }),
                    'wides',
                );
            }

            return null;
        case 'resume': {
            const l = catalog.games.filter(isWide).slice(0, Math.min(b.limit || 10, 5));

            if (l.length)
            {
                return line(
                    l.map((g) => wide(g)),
                    'wides',
                );
            }

            return null;
        }
        case 'installed':
            if (catalog.games.length)
            {
                return line(catalog.games.slice(0, 8).map((g) => tile(g, 'Installé')));
            }

            return null;
        case 'online':
            if (community.online.length)
            {
                return el(
                    'div',
                    { className: 'gens' },
                    community.online.slice(0, b.limit || 8).map((p) =>
                        el(
                            'span',
                            { className: 'gars' },
                            face(p.name, p.color, p.avatar, 52, p.guest),
                            el(
                                'span',
                                {},
                                el('strong', { textContent: p.name }),
                                el('small', {
                                    textContent: p.playing ? `Joue à ${p.playing}` : 'En ligne',
                                }),
                            ),
                        ),
                    ),
                );
            }

            return el('p', { className: 'muted', textContent: "Personne d'autre n'est en ligne." });
        case 'photos':
            if (!items.length)
            {
                return null;
            }

            if (b.style === 'mosaic')
            {
                return el(
                    'div',
                    { className: 'mosaique' },
                    items.map((i) => el('span', { className: 'still' }, cover(i.image))),
                );
            }

            return line(
                items.map((i) => el('span', { className: 'still' }, cover(i.image))),
                'stills',
            );
        case 'videos':
            if (!items.length)
            {
                return null;
            }

            if (b.style === 'big')
            {
                return el(
                    'div',
                    { className: 'videos' },
                    playable(items[0], true),
                    items.length > 1 &&
                        line(
                            items.slice(1).map((i) => playable(i)),
                            'stills',
                        ),
                );
            }

            return line(
                items.map((i) => playable(i)),
                'stills',
            );
        case 'files':
            if (!items.length)
            {
                return null;
            }

            if (b.style === 'list')
            {
                return el(
                    'div',
                    { className: 'liste' },
                    items.map((i) =>
                        flat(
                            i,
                            i.type === 'folder' ? KINDS.shares.icon : KINDS.files.icon,
                            i.type === 'folder' ? 'Dossier' : size(i.size),
                        ),
                    ),
                );
            }

            return line(items.map(fileTile));
        case 'shares':
            return items.length ? line(items.map(shareCard), 'wides') : null;
        case 'news':
            if (!items.length)
            {
                return null;
            }

            if (b.style === 'list')
            {
                return el(
                    'div',
                    { className: 'liste' },
                    items.map((i) => flat(i, KINDS.news.icon, day(i.date))),
                );
            }

            return line(items.map(newsCard), 'annonces');
        case 'events':
            return items.length ? el('div', { className: 'evenements' }, items.map(eventCard)) : null;
    }

    return null;
}
