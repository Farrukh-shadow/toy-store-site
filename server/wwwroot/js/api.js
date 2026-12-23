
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
// Возвращает сохранённую роль. Для старых сессий восстанавливает её из JWT,
// если токен есть, а значение role в localStorage отсутствует или равно guest.
const getRole = () => {
    const savedRole = localStorage.getItem('role');
    if (savedRole && savedRole !== 'guest') return savedRole.toLowerCase();

    const token = localStorage.getItem('token');
    if (token) {
        try {
            const part = token.split('.')[1];
            if (!part) throw new Error('JWT payload is missing');
            const base64 = part.replace(/-/g, '+').replace(/_/g, '/');
            const payload = JSON.parse(atob(base64.padEnd(Math.ceil(base64.length / 4) * 4, '=')));
            const role = payload.role || payload.roles ||
                payload['http://schemas.microsoft.com/ws/2008/06/identity/claims/role'] ||
                payload['http://schemas.xmlsoap.org/ws/2005/05/identity/claims/role'];
            const value = Array.isArray(role) ? role[0] : role;
            if (value) {
                const normalizedRole = String(value).toLowerCase();
                localStorage.setItem('role', normalizedRole);
                return normalizedRole;
            }
        } catch (error) {
            // Некорректный/старый токен не должен ломать отображение гостевой шапки.
        }
    }

    return 'guest';
};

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

    if (role === 'client' || role === 'admin') {
        add('Личный кабинет', 'account.html');
        add('Корзина', 'cart.html');
    }
    if (role === 'manager') add('Заказы', 'manager-orders.html');
    if (role === 'admin') add('Админ-панель', 'admin.html');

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
