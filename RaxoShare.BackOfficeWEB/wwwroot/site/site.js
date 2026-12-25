'use strict';
const at = (id) => document.getElementById(id);
at('adresse').textContent = location.port === '8443' ? location.hostname : location.host;

fetch('/api/info')
    .then((r) => r.json())
    .then((i) =>
    {
        at('dl').hidden = !i.hasInstaller;
        at('apk').hidden = !i.hasAndroid;

        if (i.hasAndroid)
        {
            at('apk').title = `Version ${i.androidVersion}`;
        }

        if (i.hasInstaller)
        {
            at('version').textContent = `Launcher ${i.launcherVersion}, pour Windows 11.`;
        }
        else
        {
            at('version').textContent = "Le launcher n'est pas encore publié sur ce serveur.";
        }

        const text = [i.name !== 'RaxoShare' && i.name, i.welcome].filter(Boolean).join(' : ');

        if (text)
        {
            at('accueil').textContent = text;
            at('accueil').hidden = false;
        }
    })
    .catch(() =>
    {});

// Carrousel : il avance seul tant que personne n'y touche.
const track = at('piste');
const slides = [...track.children];
const calm = matchMedia('(prefers-reduced-motion: reduce)').matches;

let now = 0;
let auto = !calm;

const go = (i) =>
    track.scrollTo({
        left: slides[i].offsetLeft - (track.clientWidth - slides[i].clientWidth) / 2,
        behavior: calm ? 'auto' : 'smooth',
    });

at('points').append(
    ...slides.map((s, i) =>
    {
        const b = document.createElement('button');
        b.type = 'button';
        b.setAttribute('aria-label', s.querySelector('h2').textContent);

        b.onclick = () =>
        {
            auto = false;
            go(i);
        };

        return b;
    }),
);

const mark = () =>
{
    const middle = track.scrollLeft + track.clientWidth / 2;
    const far = (s) => Math.abs(s.offsetLeft + s.clientWidth / 2 - middle);

    now = slides.reduce((best, s, i) => (far(s) < far(slides[best]) ? i : best), 0);

    [...at('points').children].forEach((b, i) =>
        i === now ? b.setAttribute('aria-current', 'true') : b.removeAttribute('aria-current'),
    );
};

track.addEventListener('scroll', mark, { passive: true });

for (const e of ['pointerdown', 'wheel', 'keydown', 'mouseenter'])
{
    track.addEventListener(e, () => (auto = false), { passive: true });
}

setInterval(() =>
{
    if (auto && !document.hidden)
    {
        go((now + 1) % slides.length);
    }
}, 6000);

mark();
