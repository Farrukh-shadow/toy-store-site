(() => {
    'use strict';

    const storageKey = 'scp-toy-store-theme';
    const root = document.documentElement;
    const validThemes = ['light', 'dark'];

    function readSavedTheme() {
        try {
            const saved = window.localStorage.getItem(storageKey);
            return validThemes.includes(saved) ? saved : 'light';
        } catch {
            // При отключённом или недоступном localStorage сайт всё равно должен работать.
            return 'light';
        }
    }

    function updateToggleLabel() {
        const button = document.getElementById('themeToggle');
        if (!button) return;

        const isDark = root.dataset.theme === 'dark';
        button.textContent = isDark ? '☀ Светлая тема' : '☾ Тёмная тема';
        button.setAttribute('aria-label', isDark ? 'Включить светлую тему' : 'Включить тёмную тему');
        button.setAttribute('aria-pressed', String(isDark));
        button.title = isDark ? 'Переключить на светлую тему' : 'Переключить на тёмную тему';
    }

    function applyTheme(theme, save = false) {
        const nextTheme = validThemes.includes(theme) ? theme : 'light';

        root.dataset.theme = nextTheme;
        root.style.colorScheme = nextTheme;

        if (save) {
            try {
                window.localStorage.setItem(storageKey, nextTheme);
            } catch {
                // Текущая страница всё равно переключится, даже если сохранение недоступно.
            }
        }

        const themeColor = document.querySelector('meta[name="theme-color"]');
        if (themeColor) {
            themeColor.setAttribute('content', nextTheme === 'dark' ? '#17181d' : '#ffffff');
        }

        updateToggleLabel();
    }

    function createToggle() {
        if (document.getElementById('themeToggle')) {
            updateToggleLabel();
            return;
        }

        const host = document.querySelector('.header-actions')
            || document.querySelector('.header-main')
            || document.querySelector('.welcome-screen');

        if (!host) return;

        const button = document.createElement('button');
        button.type = 'button';
        button.id = 'themeToggle';
        button.className = 'theme-toggle';
        button.addEventListener('click', () => {
            const nextTheme = root.dataset.theme === 'dark' ? 'light' : 'dark';
            applyTheme(nextTheme, true);
        });

        host.appendChild(button);
        updateToggleLabel();
    }

    function initialize() {
        applyTheme(readSavedTheme());
        createToggle();
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', initialize, { once: true });
    } else {
        initialize();
    }

    // Синхронизируем выбранную тему между открытыми вкладками сайта.
    window.addEventListener('storage', (event) => {
        if (event.key === storageKey || event.key === null) {
            applyTheme(readSavedTheme());
        }
    });
})();
