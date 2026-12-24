(() => {
    'use strict';

    const reduceMotion = window.matchMedia
        && window.matchMedia('(prefers-reduced-motion: reduce)').matches;

    function addSantaHat(logo) {
        if (!logo || logo.querySelector('.winter-santa-hat')) return;

        const hat = document.createElement('span');
        hat.className = 'winter-santa-hat';
        hat.setAttribute('aria-hidden', 'true');

        const pom = document.createElement('span');
        pom.className = 'winter-santa-pom';
        hat.appendChild(pom);
        logo.appendChild(hat);

        const year = document.createElement('span');
        year.className = 'winter-season-year';
        year.textContent = '2027';
        year.setAttribute('aria-label', 'Новогодний сезон 2027');
        logo.appendChild(year);
    }

    function addSeasonBadge() {
        const announcement = document.querySelector('.announcement');
        if (announcement && !announcement.querySelector('.winter-season-badge')) {
            const badge = document.createElement('span');
            badge.className = 'winter-season-badge';
            badge.textContent = '✦ ЗИМА · 2027';
            announcement.appendChild(badge);
            return;
        }

        const welcomePanel = document.querySelector('.welcome-panel');
        const authContent = document.querySelector('.auth-content');
        const host = welcomePanel || authContent;
        if (host && !host.querySelector('.winter-season-chip')) {
            const chip = document.createElement('div');
            chip.className = 'winter-season-chip';
            chip.textContent = '✦ ЗИМНЯЯ КОЛЛЕКЦИЯ · 2027';
            host.insertBefore(chip, host.firstChild);
        }
    }

    function addWelcomeHat() {
        const title = document.querySelector('.welcome-panel h1');
        if (!title || title.querySelector('.winter-welcome-hat')) return;

        const hat = document.createElement('span');
        hat.className = 'winter-welcome-hat';
        hat.setAttribute('aria-hidden', 'true');
        title.appendChild(hat);
    }

    function addSnow() {
        if (document.querySelector('.winter-effects')) return;

        const effects = document.createElement('div');
        effects.className = 'winter-effects';
        effects.setAttribute('aria-hidden', 'true');

        const snow = document.createElement('div');
        snow.className = 'winter-snow';

        if (!reduceMotion) {
            const symbols = ['❄', '✧', '·', '❅'];
            for (let i = 0; i < 30; i += 1) {
                const flake = document.createElement('span');
                flake.className = 'winter-flake';
                flake.textContent = symbols[i % symbols.length];
                flake.style.left = ((i * 37 + 11) % 100) + '%';
                flake.style.setProperty('--flake-size', (8 + (i % 4) * 3) + 'px');
                flake.style.setProperty('--flake-duration', (9 + (i % 8) * 1.7) + 's');
                flake.style.setProperty('--flake-delay', (-((i * 1.91) % 17)) + 's');
                flake.style.setProperty('--flake-drift', (((i % 2) ? 1 : -1) * (18 + (i % 5) * 9)) + 'px');
                flake.style.setProperty('--flake-opacity', (0.32 + (i % 5) * 0.1));
                snow.appendChild(flake);
            }
        }

        const snowman = document.createElement('span');
        snowman.className = 'winter-snowman';
        snowman.textContent = '⛄';
        snowman.setAttribute('role', 'presentation');

        effects.append(snow, snowman);
        document.body.appendChild(effects);
    }

    function initialize() {
        document.documentElement.dataset.season = 'winter-2027';

        document.querySelectorAll('.logo').forEach(addSantaHat);
        addWelcomeHat();
        addSeasonBadge();
        addSnow();
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', initialize, { once: true });
    } else {
        initialize();
    }
})();
