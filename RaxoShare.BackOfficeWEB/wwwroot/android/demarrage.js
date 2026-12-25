'use strict';

/** Animation et mélodie de démarrage, une fois par onglet. Un clic ou une touche les passe. */
async function boot()
{
    const box = $('boot');
    const wait = (ms) => new Promise((r) => setTimeout(r, ms));

    const action = () =>
        new Promise((r) =>
        {
            box.addEventListener('pointerdown', r, { once: true });
            addEventListener('keydown', r, { once: true });
        });

    if (sessionStorage.getItem('raxo-boot'))
    {
        return box.remove();
    }

    sessionStorage.setItem('raxo-boot', '1');
    const calm = matchMedia('(prefers-reduced-motion: reduce)').matches;
    let tune = null;

    if (!calm && localStorage.getItem('raxo-sound') !== 'off')
    {
        tune = new Audio('/android/demarrage.wav');

        try
        {
            await Promise.race([
                tune.play(),
                wait(2500).then(() =>
                {
                    throw new Error('lent');
                }),
            ]);
        }
        catch (e)
        {
            // Le navigateur interdit le son avant un premier geste : ce geste sert de bouton d'allumage.
            if (e.name === 'NotAllowedError')
            {
                $('boot-go').hidden = false;
                $('boot-go').focus();

                await new Promise((r) =>
                {
                    box.addEventListener('click', r, { once: true });
                });

                $('boot-go').hidden = true;

                await tune.play().catch(() =>
                {});
            }
            else
            {
                tune.pause();
                tune = null;
            }
        }
    }

    box.classList.add('run');
    const skipped = await Promise.race([wait(calm ? 900 : 3100), action().then(() => true)]);

    if (skipped)
    {
        tune?.pause();
    }

    box.classList.add('out');
    await wait(calm ? 0 : 500);
    box.remove();
}

const booted = boot();
