
const isSameOriginApi = location.port === '5238' ||
    location.hostname.endsWith('.ngrok-free.dev') ||
    location.hostname.endsWith('.ngrok-free.app');
const API_HOST = isSameOriginApi ? '' : 'https://matriarch-oversweet-climate.ngrok-free.dev';

const $ = id => document.getElementById(id);

// Общая функция запросов к серверу
async function api(url, method = 'GET', body = null) {
    const headers = {
        'Content-Type': 'application/json',
        'ngrok-skip-browser-warning': '1'
    };

    const token = localStorage.getItem('token');

    if (token) {
        headers['Authorization'] = 'Bearer ' + token;
    }

    const response = await fetch(API_HOST + '/api' + url, {
        method,
        headers,
        body: body ? JSON.stringify(body) : null
    });

    const data = await response.json().catch(() => null);

    if (!response.ok) {
        throw new Error(data?.error || 'Ошибка ' + response.status);
    }

    return data;
}

// Получение роли пользователя
const getRole = () => localStorage.getItem('role') || 'guest';

// Очистка пользовательской сессии
function clearSession() {
    const had = localStorage.getItem('hasAccount');

    localStorage.clear();

    if (had) {
        localStorage.setItem('hasAccount', had);
    }
}

// Выход из аккаунта
function logout() {
    clearSession();
    location.href = 'login.html?mode=login';
}

// Форматирование цены
const money = n => Number(n).toLocaleString('ru-RU') + ' ₽';

// Безопасное создание HTML-элементов
function el(tag, cls, text) {
    const element = document.createElement(tag);

    if (cls) element.className = cls;
    if (text != null) element.textContent = text;

    return element;
}

// Шапка сайта в зависимости от роли
function renderHeader() {
    const role = getRole();
    const header = $('header');

    if (!header) return;

    header.className = 'header';

    const add = (text, href) => {
        const link = el('a', '', text);
        link.href = href;
        header.appendChild(link);
        return link;
    };

    add('Каталог', 'index.html');

    if (role === 'client' || role === 'admin' || role === 'manager') {
        if (role === 'client' || role === 'admin' || role === 'manager') add('Корзина', 'cart.html');
        add('Личный кабинет', 'account.html');
    }

    if (role === 'manager') {
        add('Заказы', 'manager-orders.html');
    }

    if (role === 'admin') {
        add('Админ-панель', 'admin.html');
    }

    if (role === 'guest') {
        add('Войти', 'login.html');
    } else {
        const exit = add(
            'Выйти (' + (localStorage.getItem('fullName') || '') + ')',
            '#'
        );

        exit.onclick = event => {
            event.preventDefault();
            logout();
        };
    }
}
