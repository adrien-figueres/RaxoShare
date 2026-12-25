'use strict';
/* Backoffice : droits et limites d'un dossier partagé, pour chaque rôle et chaque compte. Le serveur refait tous les contrôles (GestionnaireRepertoires.Droits.cs).
   Ces droits sont indépendants de ceux de Windows ou de Linux, que RaxoShare ne modifie jamais. */
const RIGHT_KEYS = [
    'readFolders',
    'createFolders',
    'editFolders',
    'deleteFolders',
    'readFiles',
    'createFiles',
    'editFiles',
    'deleteFiles',
];

const RIGHT_LEVELS = [
    ['none', 'Aucun accès', []],
    ['read', 'Lecture', ['readFolders', 'readFiles']],
    ['write', 'Lecture et écriture', ['readFolders', 'readFiles', 'createFolders', 'createFiles']],
    [
        'edit',
        'Modification',
        ['readFolders', 'readFiles', 'createFolders', 'createFiles', 'editFolders', 'editFiles'],
    ],
    ['full', 'Contrôle total', RIGHT_KEYS],
];

const RIGHT_ROWS = [
    [
        'Dossiers',
        [
            ['readFolders', 'Ouvrir'],
            ['createFolders', 'Créer'],
            ['editFolders', 'Renommer'],
            ['deleteFolders', 'Supprimer'],
        ],
    ],
    [
        'Fichiers',
        [
            ['readFiles', 'Lire et télécharger'],
            ['createFiles', 'Ajouter'],
            ['editFiles', 'Renommer, remplacer'],
            ['deleteFiles', 'Supprimer'],
        ],
    ],
];

const MEGA = 1024 * 1024;
const GIGA = 1024 * MEGA;

const rightsOf = (keys) => Object.fromEntries(RIGHT_KEYS.map((key) => [key, keys.includes(key)]));

/** Niveau qui correspond exactement à ces droits, ou « custom ». */
function levelOf(rights)
{
    const level = RIGHT_LEVELS.find(([, , keys]) =>
        RIGHT_KEYS.every((key) => rights[key] === keys.includes(key)),
    );

    if (level)
    {
        return level[0];
    }

    return 'custom';
}

/** Rôles et comptes à qui donner des droits. Les fondateurs les ont toujours tous. */
function rightHolders(admin)
{
    const roles = admin.roles
        .filter((role) => role.level !== 'founder')
        .map((role) => ({ kind: 'role', id: role.id, name: role.name, note: 'Rôle' }));

    const accounts = admin.users
        .filter((user) => user.role !== 'founder')
        .map((user) => ({ kind: 'account', id: user.id, name: user.name, note: `Compte ${user.login}` }));

    return [...roles, { kind: 'role', id: 'guest', name: 'Invités', note: 'Sans compte' }, ...accounts];
}

const holderKey = (holder) => holder.kind + ':' + holder.id;

/** Cases à cocher d'une règle personnalisée. changed est appelé après chaque clic. */
function rightsGrid(rule, changed)
{
    const readOnly = rule.kind === 'role' && rule.id === 'guest';

    const toggle = (key, checked) =>
    {
        rule.rights[key] = checked;

        // Sans ouvrir le dossier, aucun autre droit n'a de sens.
        if (key === 'readFolders' && !checked)
        {
            rule.rights = rightsOf([]);
        }
        else if (checked)
        {
            rule.rights.readFolders = true;
        }

        changed();
    };

    const box = ([key, label]) =>
        el(
            'label',
            { className: 'case' },
            el('input', {
                type: 'checkbox',
                checked: rule.rights[key],
                disabled: readOnly && !key.startsWith('read'),
                onchange: (e) => toggle(key, e.target.checked),
            }),
            label,
        );

    return el(
        'div',
        { className: 'cases' },
        RIGHT_ROWS.map(([title, boxes]) =>
            el(
                'fieldset',
                {},
                el('legend', { textContent: title }),
                boxes.map(box),
            ),
        ),
    );
}

function ruleRow(rule, holder, redraw, remove)
{
    const readOnly = rule.kind === 'role' && rule.id === 'guest';
    const levels = RIGHT_LEVELS.filter(([id]) => !readOnly || ['none', 'read'].includes(id));

    const level = el(
        'select',
        { ariaLabel: `Droits de ${holder.name}` },
        levels.map(([value, textContent]) => el('option', { value, textContent })),
        el('option', { value: 'custom', textContent: 'Personnalisé' }),
    );

    level.value = rule.open ? 'custom' : levelOf(rule.rights);

    level.onchange = () =>
    {
        const chosenLevel = RIGHT_LEVELS.find(([id]) => id === level.value);
        rule.open = !chosenLevel;

        if (chosenLevel)
        {
            rule.rights = rightsOf(chosenLevel[2]);
        }

        redraw();
    };

    return el(
        'div',
        { className: 'regle' },
        el(
            'div',
            {},
            el('strong', { textContent: holder.name }),
            el('small', { textContent: holder.note }),
        ),
        level,
        toolButton(ICONS.bin, `Retirer ${holder.name}`, remove),
        level.value === 'custom' && rightsGrid(rule, redraw),
    );
}

/** Droits d'un dossier partagé, ou d'un de ses sous-dossiers. */
async function rightsDialog(share, path = '')
{
    const d = $('question');
    const query = path ? '?path=' + encodeURIComponent(path) : '';
    const address = `/admin/shares/${share.id}/rights${query}`;
    const [current, admin] = await Promise.all([api(address), api('/admin')]);

    const holders = rightHolders(admin);
    const holderOf = (rule) => holders.find((holder) => holderKey(holder) === holderKey(rule));

    // Un compte ou un rôle supprimé depuis n'a plus rien à faire ici.
    const rules = current.rules
        .filter((rule) => holderOf(rule))
        .map((rule) => ({ ...rule, rights: { ...rule.rights } }));

    const name = path ? path.split('/').pop() : share.name;
    const parent = current.from ? `du dossier « ${current.from} »` : `de « ${share.name} »`;
    let own = current.own || !path;

    const body = el('div', { className: 'form' });
    const error = el('p', { className: 'error' });

    const save = guardError(error, async (list) =>
    {
        await api(address, 'PUT', { rules: list });
        d.close();
        toast('Droits enregistrés.');
        await route(true);
    });

    const adder = () =>
    {
        const free = holders.filter(
            (holder) => !rules.some((rule) => holderKey(rule) === holderKey(holder)),
        );

        if (!free.length)
        {
            return '';
        }

        const choice = el(
            'select',
            { ariaLabel: 'Rôle ou compte à ajouter' },
            free.map((holder) =>
                el('option', { value: holderKey(holder), textContent: `${holder.name} (${holder.note})` }),
            ),
        );

        const add = () =>
        {
            const holder = free.find((x) => holderKey(x) === choice.value);
            rules.push({ kind: holder.kind, id: holder.id, rights: rightsOf(['readFolders', 'readFiles']) });
            draw();
        };

        return el('div', { className: 'ajout' }, choice, btn('Ajouter', add));
    };

    const inherited = () => [
        el('p', { textContent: `Ce dossier suit les droits ${parent}.` }),
        el(
            'div',
            { className: 'actions' },
            btn(
                'Lui donner ses propres droits',
                () =>
                {
                    own = true;
                    draw();
                },
                true,
            ),
            btn('Fermer', () => d.close()),
        ),
    ];

    const editor = () => [
        el(
            'div',
            { className: 'regles' },
            el(
                'div',
                { className: 'regle fixe' },
                el(
                    'div',
                    {},
                    el('strong', { textContent: 'Fondateurs' }),
                    el('small', { textContent: 'Toujours le contrôle total' }),
                ),
            ),
            rules.map((rule) =>
                ruleRow(rule, holderOf(rule), draw, () =>
                {
                    rules.splice(rules.indexOf(rule), 1);
                    draw();
                }),
            ),
        ),
        adder(),
        el('p', {
            className: 'muted',
            textContent:
                "La règle d'un compte passe avant celle de son rôle. Un rôle ou un compte absent de la liste n'a aucun accès. Pour atteindre un sous-dossier, il faut aussi pouvoir ouvrir ceux qui le contiennent.",
        }),
        error,
        el(
            'div',
            { className: 'actions' },
            btn(
                'Enregistrer',
                () => save(rules.map(({ kind, id, rights }) => ({ kind, id, rights }))),
                true,
            ),
            path && current.own && btn('Reprendre les droits du dossier parent', () => save(null)),
            btn('Annuler', () => d.close()),
        ),
    ];

    const others = () =>
        !path &&
        current.folders.length > 0 &&
        el(
            'details',
            {},
            el('summary', {
                textContent: `${plural(current.folders.length, 'sous-dossier a', 'sous-dossiers ont')} leurs propres droits`.replace(
                    'a leurs',
                    'a ses',
                ),
            }),
            el(
                'div',
                { className: 'chips' },
                current.folders.map((folder) => btn(folder, guard(() => rightsDialog(share, folder)))),
            ),
        );

    function draw()
    {
        body.replaceChildren(...[own ? editor() : inherited(), others()].flat().filter(Boolean));
    }

    draw();
    d.className = 'ask large';
    d.setAttribute('aria-label', `Droits de ${name}`);
    d.onclose = null;
    d.onclick = null;

    d.replaceChildren(
        el('h2', { textContent: `Droits de ${name}` }),
        el('p', {
            textContent:
                'Ces droits sont propres à RaxoShare. Ceux du système du serveur ne sont jamais modifiés, et gardent le dernier mot.',
        }),
        current.problem
            ? el('p', { className: 'attention', textContent: `Côté système : ${current.problem}` })
            : '',
        body,
    );

    if (!d.open)
    {
        d.showModal();
    }
}

/** Montre une erreur dans la boîte de dialogue, que le message du bas de page laisserait cachée. */
const guardError = (place, run) => async (value) =>
{
    place.textContent = '';

    try
    {
        await run(value);
    }
    catch (e)
    {
        place.textContent = e.message;
    }
};

// ---------- limites ----------
const noLimits = { maxFile: 0, quota: 0, daily: 0, speed: 0, blocked: [] };

function limitsText(limits)
{
    const parts = [
        limits.quota && `${size(limits.quota)} au total`,
        limits.maxFile && `${size(limits.maxFile)} par fichier`,
        limits.daily && `${size(limits.daily)} par jour et par personne`,
        limits.speed && `${size(limits.speed)} par seconde`,
        limits.blocked.length && `sans ${limits.blocked.join(', ')}`,
    ];

    return parts.filter(Boolean).join(', ');
}

function limitsDialog(share)
{
    const d = $('question');
    const limits = share.limits || noLimits;
    const error = el('p', { className: 'error' });

    const amount = (value, unit) =>
        el('input', {
            type: 'number',
            min: 0,
            step: 'any',
            placeholder: 'Sans limite',
            value: value ? String(Math.round((value / unit) * 100) / 100) : '',
        });

    const maxFile = amount(limits.maxFile, MEGA);
    const quota = amount(limits.quota, GIGA);
    const daily = amount(limits.daily, GIGA);
    const speed = amount(limits.speed, MEGA);

    const blocked = el('input', {
        value: limits.blocked.map((extension) => extension.slice(1)).join(', '),
        placeholder: 'exe, bat, iso',
    });

    const bytes = (input, unit) => Math.round((Number(input.value) || 0) * unit);

    const save = guardError(error, async () =>
    {
        await api(`/admin/shares/${share.id}/limits`, 'PUT', {
            maxFile: bytes(maxFile, MEGA),
            quota: bytes(quota, GIGA),
            daily: bytes(daily, GIGA),
            speed: bytes(speed, MEGA),
            blocked: blocked.value.split(/[\s,;]+/).filter(Boolean),
        });

        d.close();
        toast('Limites enregistrées.');
        await route(true);
    });

    const form = el(
        'form',
        {
            onsubmit: (e) =>
            {
                e.preventDefault();
                save();
            },
        },
        el(
            'div',
            { className: 'trois' },
            field('Taille totale du dossier (Go)', quota),
            field('Taille maximale d’un fichier (Mo)', maxFile),
            field('Envoi par personne et par jour (Go)', daily),
            field('Vitesse de chaque envoi (Mo par seconde)', speed),
        ),
        field('Extensions refusées', blocked),
        error,
        el(
            'div',
            { className: 'actions' },
            el('button', { className: 'btn main', textContent: 'Enregistrer' }),
            btn('Annuler', () => d.close()),
        ),
    );

    d.className = 'ask large';
    d.setAttribute('aria-label', `Limites de ${share.name}`);
    d.onclose = null;
    d.onclick = null;

    d.replaceChildren(
        el('h2', { textContent: `Limites de ${share.name}` }),
        el('p', {
            textContent:
                "Une case vide ne limite rien. Ces limites s'appliquent à tout le monde, fondateurs compris, et seulement à ce qui passe par RaxoShare.",
        }),
        form,
    );

    d.showModal();
}
