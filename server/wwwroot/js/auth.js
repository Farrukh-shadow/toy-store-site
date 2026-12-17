
const authForm = document.getElementById('authForm');

let mode = new URLSearchParams(window.location.search).get('mode');

if (mode !== 'register') {
    mode = 'login';
}

function updateAuthMode() {

    const isRegister = mode === 'register';

    document.getElementById('authTitle').textContent =
        isRegister
            ? 'Создайте аккаунт для продолжения'
            : 'Введите адрес почты и пароль для продолжения';

    document.getElementById('nameField').hidden = !isRegister;

    document.getElementById('fullName').required = isRegister;

    document.getElementById('password').autocomplete =
        isRegister ? 'new-password' : 'current-password';

    document.getElementById('submitBtn').textContent =
        isRegister ? 'Зарегистрироваться' : 'Войти';

    document.getElementById('toggleMode').textContent =
        isRegister
            ? 'Уже есть аккаунт? Войти'
            : 'Нет аккаунта? Регистрация';
}

// Переключение режимов

document.getElementById('toggleMode').addEventListener('click', event => {

    event.preventDefault();

    mode = mode === 'login' ? 'register' : 'login';

    updateAuthMode();

    document.getElementById('authError').textContent = '';
});

// Отправка формы

authForm.addEventListener('submit', async event => {

    event.preventDefault();

    const error = document.getElementById('authError');
    error.textContent = '';

    if (!authForm.reportValidity()) {
        return;
    }

    const body = {
        email: document.getElementById('email').value.trim(),
        password: document.getElementById('password').value
    };

    if (mode === 'register') {
        body.fullName =
            document.getElementById('fullName').value.trim();
    }

    const submitBtn = document.getElementById('submitBtn');
    submitBtn.disabled = true;

    try {

        const result = await api(
            mode === 'register' ? '/auth/register' : '/auth/login',
            'POST',
            body
        );

        localStorage.setItem('token', result.token);
        localStorage.setItem('role', result.role);
        localStorage.setItem('fullName', result.fullName);

        // После авторизации открываем каталог
        window.location.href = 'index.html';

    } catch (e) {

        error.textContent = e.message;

    } finally {

        submitBtn.disabled = false;
    }
});

// Google пока не подключён к серверу

document.getElementById('googleBtn').addEventListener('click', () => {
    document.getElementById('authError').textContent =
        'Вход через Google пока не подключён.';
});

// Гостевой доступ

document.querySelector('.guest-link').addEventListener('click', () => {
    localStorage.clear();
});

// Первоначальная настройка

updateAuthMode();
