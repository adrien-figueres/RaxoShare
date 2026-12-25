'use strict';

/* Backoffice : nom de domaine, certificat, accès depuis internet et chiffrement des sauvegardes. */
const GLOBE =
    'M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18zM3.4 12h17.2M12 3.2c5 5 5 12.6 0 17.6M12 3.2c-5 5-5 12.6 0 17.6';

const HOUSE = 'M4 11.2 12 4l8 7.2V19a1.6 1.6 0 0 1-1.6 1.6H5.6A1.6 1.6 0 0 1 4 19z';

function domainState(d)
{
    const s = d.settings;
    const st = d.status;

    const until =
        st.certificateUntil &&
        new Date(st.certificateUntil).toLocaleDateString('fr-FR', {
            day: 'numeric',
            month: 'long',
            year: 'numeric',
        });

    let resume;

    if (!s.name)
    {
        resume = ['Réseau local seulement', "Le serveur n'a pas de nom de domaine."];
    }
    else if (st.state === 'working')
    {
        resume = ['Mise en place en cours', (st.step || 'Démarrage') + '…'];
    }
    else if (st.state === 'failed')
    {
        resume = ["Le nom de domaine n'est pas prêt", st.error, true];
    }
    else
    {
        resume = [
            s.name + ' est prêt',
            until
                ? `Certificat reconnu, valable jusqu'au ${until} et renouvelé tout seul.`
                : "Sans certificat reconnu : l'empreinte reste à vérifier sur chaque appareil.",
        ];
    }

    const [title, text, bad] = resume;

    return el(
        'div',
        { className: 'etat' + (bad ? ' alerte' : '') },
        el('span', { className: 'voyant' }),
        el(
            'div',
            {},
            el('h2', { textContent: title }),
            el('p', { textContent: text }),
            bad && st.nextTry && el('p', { textContent: 'Prochain essai ' + when(st.nextTry) + '.' }),
        ),
        s.name &&
            st.state !== 'working' &&
            founder() &&
            el(
                'div',
                { className: 'actions' },
                btn(
                    'Vérifier maintenant',
                    act('Vérification lancée.', () => api('/admin/domain/retry', 'POST')),
                ),
            ),
    );
}

async function domainPage()
{
    const [d, providers] = await Promise.all([api('/admin/domain'), api('/admin/domain/providers')]);

    const s = { ...d.settings };
    const access = { ...(d.access || { adminLocal: true, guestsLocal: true }) };
    const keys = {};

    let on = !!s.name;

    const choices = el('div', { className: 'portees' });
    const details = el('div', { className: 'form' });

    const choice = (icon_, title, text, value) =>
    {
        const b = el(
            'button',
            {
                type: 'button',
                className: 'portee',
                onclick: () =>
                {
                    on = value;
                    draw();
                },
            },
            el('span', { className: 'ico-rond' }, icon(icon_)),
            el('span', {}, el('strong', { textContent: title }), el('small', { textContent: text })),
        );

        b.setAttribute('aria-pressed', String(on === value));
        return b;
    };

    const name = el('input', {
        value: s.name,
        placeholder: 'jeux.mondomaine.fr',
        autocomplete: 'off',
        spellcheck: false,
    });

    function draw()
    {
        choices.replaceChildren(
            choice(HOUSE, 'Réseau local seulement', "Rien n'est visible depuis internet.", false),
            choice(GLOBE, 'Nom de domaine', 'Vos machines joignent le serveur de partout.', true),
        );

        details.replaceChildren(...(on ? domainFields() : []));
    }

    function domainFields()
    {
        const p = providers.find((x) => x.id === s.provider);

        const chips = el(
            'div',
            { className: 'chips' },
            providers.map((x) =>
            {
                const b = btn(
                    x.name,
                    () =>
                    {
                        s.provider = x.id;
                        draw();
                    },
                    x === p,
                );

                b.setAttribute('aria-pressed', String(x === p));
                return b;
            }),
        );

        const row = [
            el(
                'div',
                { className: 'panel form' },
                el('h2', { textContent: 'Nom de domaine' }),
                field('Nom complet', name),
                el(
                    'div',
                    {},
                    el('span', { className: 'muted', textContent: 'Où ce nom est-il géré ?' }),
                    el('br'),
                    chips,
                ),
                p && el('p', { className: 'muted', textContent: p.help }),
                p &&
                    !p.automatic &&
                    el('p', {
                        textContent: d.status.publicAddress
                            ? `Adresse publique : ${d.status.publicAddress}`
                            : "L'adresse publique s'affichera ici après l'enregistrement.",
                    }),
                p &&
                    !p.automatic &&
                    !d.canUsePort80 &&
                    el('p', {
                        className: 'bad',
                        textContent:
                            'Avec Docker, le certificat automatique demande un autre fournisseur de la liste.',
                    }),
                p?.keyPage &&
                    el(
                        'div',
                        {},
                        el('a', {
                            className: 'btn',
                            href: p.keyPage,
                            target: '_blank',
                            rel: 'noopener noreferrer',
                            textContent: 'Ouvrir la page des clés',
                        }),
                    ),
                p?.keys.length > 0 &&
                    el(
                        'div',
                        { className: 'trois' },
                        p.keys.map((k) =>
                            field(
                                k.label,
                                el('input', {
                                    type: 'password',
                                    autocomplete: 'off',
                                    value: keys[k.id] || '',
                                    placeholder: d.savedKeys.includes(k.id) ? 'Déjà enregistrée' : '',
                                    oninput: (e) => (keys[k.id] = e.target.value),
                                }),
                            ),
                        ),
                    ),
            ),
        ];

        const terms = el(
            'label',
            { className: 'check' },
            el('input', {
                type: 'checkbox',
                checked: s.termsAccepted,
                onchange: (e) => (s.termsAccepted = e.target.checked),
            }),
            el(
                'span',
                {},
                "J'accepte les ",
                el('a', {
                    href: 'https://letsencrypt.org/repository/',
                    target: '_blank',
                    rel: 'noopener noreferrer',
                    textContent: "conditions de Let's Encrypt",
                }),
            ),
        );

        row.push(
            el(
                'div',
                { className: 'panel form' },
                el('h2', { textContent: 'Certificat HTTPS' }),
                check('Obtenir un certificat reconnu', s.certificate, (e) =>
                {
                    s.certificate = e.target.checked;
                    draw();
                }),
                s.certificate && terms,
                s.certificate &&
                    check('Imposer HTTPS aux navigateurs (HSTS)', s.hsts, (e) => (s.hsts = e.target.checked)),
                el('p', {
                    className: 'muted',
                    textContent:
                        "Gratuit, demandé à Let's Encrypt et renouvelé tout seul. Le nom de domaine figurera dans un registre public." +
                        (p && !p.automatic ? ' Le port 80 de votre box doit aussi mener à ce PC.' : ''),
                }),
            ),
        );

        const limits = [
            check(
                'Backoffice sur le réseau local seulement',
                access.adminLocal,
                (e) => (access.adminLocal = e.target.checked),
            ),
            check(
                'Invités sur le réseau local seulement',
                access.guestsLocal,
                (e) => (access.guestsLocal = e.target.checked),
            ),
        ];

        if (!d.canLimit)
        {
            limits.forEach((x) => (x.firstElementChild.disabled = true));
        }

        row.push(
            el(
                'div',
                { className: 'panel form' },
                el('h2', { textContent: 'Accès depuis internet' }),
                limits,
                el('p', {
                    className: d.canLimit ? 'muted' : 'bad',
                    textContent: d.canLimit
                        ? "Conseillé. Si vous ouvrez cette page par internet, vous n'y aurez plus accès de cette façon."
                        : "Sans effet avec Docker, qui cache l'adresse des appareils. Installez le service Windows avant d'ouvrir le serveur sur internet.",
                }),
            ),
        );

        row.push(
            el(
                'div',
                { className: 'avis' },
                el(
                    'div',
                    {},
                    icon(ALERT),
                    `Sur votre box, redirigez le port TCP ${d.port} vers ce PC. RaxoShare ne peut pas le faire à votre place. Un VPN actif sur ce PC fausserait l'adresse publique${d.status.publicAddress ? ` (${d.status.publicAddress} actuellement)` : ''} : coupez-le.`,
                ),
            ),
        );

        return row;
    }

    draw();
    const save = el('button', { className: 'btn main', textContent: 'Enregistrer' });

    const form = el(
        'form',
        { className: 'form' },
        choices,
        details,
        founder() && el('div', { className: 'actions' }, save),
    );

    form.onsubmit = guard(async (ev) =>
    {
        ev.preventDefault();

        if (on && !name.value.trim())
        {
            throw new Error('Entrez le nom de domaine.');
        }

        if (
            !on &&
            d.settings.name &&
            !(await ask(
                `Retirer ${d.settings.name} ? Les machines connectées par ce nom ne joindront plus le serveur.`,
                'Retirer',
            ))
        )
        {
            return;
        }

        save.disabled = true;
        save.textContent = 'Vérification…';

        try
        {
            await api('/admin/domain', 'PUT', {
                settings: on
                    ? { ...s, name: name.value }
                    : { name: '', provider: '', certificate: true, termsAccepted: false, hsts: false },
                access: on ? access : null,
                keys,
            });
        }
        finally
        {
            save.disabled = false;
            save.textContent = 'Enregistrer';
        }

        toast('Accès enregistré.');
        await route(true);
    });

    if (!founder())
    {
        form.querySelectorAll('input, button').forEach((x) => (x.disabled = true));
    }

    const password = () =>
        formDialog(
            d.backupsEncrypted ? 'Changer le mot de passe' : 'Chiffrer les sauvegardes',
            [
                [
                    'password',
                    'Mot de passe (10 caractères au moins)',
                    { type: 'password', minLength: 10, required: true, autocomplete: 'new-password' },
                ],
                ['again', 'Confirmez', { type: 'password', required: true, autocomplete: 'new-password' }],
            ],
            'Enregistrer',
            act('Les prochaines sauvegardes seront chiffrées.', (v) =>
            {
                if (v.password !== v.again)
                {
                    throw new Error('Les deux mots de passe sont différents.');
                }

                return api('/admin/backups/password', 'PUT', { password: v.password });
            }),
        );

    if (d.status.state === 'working')
    {
        setTimeout(() =>
        {
            if (
                location.hash === '#/domain' &&
                !form.contains(document.activeElement) &&
                !$('question').open
            )
            {
                route(true);
            }
        }, 3000);
    }

    return [
        el('h1', { textContent: 'Domaine et sécurité' }),
        domainState(d),
        locked(),
        form,
        el(
            'section',
            { className: 'panel form' },
            el('h2', { textContent: 'Chiffrement' }),
            facts([
                ['Échanges et téléchargements', state.tls12 ? 'TLS 1.3 et 1.2' : 'TLS 1.3'],
                ['Mots de passe des comptes', 'Empreintes PBKDF2, jamais en clair'],
                ['Sauvegardes', d.backupsEncrypted ? 'AES-256' : 'Non chiffrées'],
            ]),
            el('p', {
                className: 'muted',
                textContent:
                    'Le mot de passe des sauvegardes est indispensable pour les restaurer sur un autre PC. Personne ne peut le retrouver. La copie de la bibliothèque et les sauvegardes déjà faites ne sont pas chiffrées.',
            }),
            founder() &&
                el(
                    'div',
                    { className: 'actions' },
                    btn(
                        d.backupsEncrypted ? 'Changer le mot de passe' : 'Chiffrer les sauvegardes',
                        password,
                    ),
                    d.backupsEncrypted &&
                        btn(
                            'Ne plus chiffrer',
                            act(
                                'Les prochaines sauvegardes ne seront plus chiffrées.',
                                () => api('/admin/backups/password', 'PUT', { password: null }),
                                'Ne plus chiffrer les sauvegardes ? Gardez le mot de passe pour ouvrir les anciennes.',
                            ),
                        ),
                ),
        ),
    ];
}
