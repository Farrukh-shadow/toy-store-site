
const authForm = document.getElementById('authForm');

let mode = new URLSearchParams(window.location.search).get('mode');

if (mode !== 'register') {
    mode = 'login';
}

const confirmPasswordField =
    document.getElementById('confirmPasswordField');

const confirmPassword =
    document.getElementById('confirmPassword');

const guestLink =
    document.getElementById('guestLink');

function updateAuthMode() {
    const isRegister = mode === 'register';

    // Заголовок
    document.getElementById('authTitle').textContent =
        isRegister
            ? 'Создайте аккаунт для продолжения'
            : 'Введите адрес почты и пароль для продолжения';

    // Поле имени
    document.getElementById('nameField').hidden = !isRegister;
    document.getElementById('fullName').required = isRegister;

    // Подтверждение пароля
    confirmPasswordField.hidden = !isRegister;
    confirmPassword.required = isRegister;

    // Автозаполнение
    document.getElementById('password').autocomplete =
        isRegister ? 'new-password' : 'current-password';

    // Текст кнопки
    document.getElementById('submitBtn').textContent =
        isRegister ? 'Зарегистрироваться' : 'Войти';

    // Переключение режима
    document.getElementById('toggleMode').textContent =
        isRegister
            ? 'Уже есть аккаунт? Войти'
            : 'Нет аккаунта? Регистрация';

    // Убираем гостевой вход при регистрации
    guestLink.hidden = isRegister;

    // Очищаем подтверждение пароля
    confirmPassword.value = '';
}

// Переключение между входом и регистрацией

document.getElementById('toggleMode').addEventListener('click', event => {
    event.preventDefault();

    mode = mode === 'login' ? 'register' : 'login';

    document.getElementById('authError').textContent = '';

    updateAuthMode();
});

// Обработка отправки формы

authForm.addEventListener('submit', async event => {
    event.preventDefault();

    const error = document.getElementById('authError');
    const submitBtn = document.getElementById('submitBtn');

    error.textContent = '';

    if (!authForm.reportValidity()) {
        return;
    }

    const body = {
        email: document.getElementById('email').value.trim(),
        password: document.getElementById('password').value
    };

    if (mode === 'register') {

        const fullName =
            document.getElementById('fullName').value.trim();

        const passwordConfirm = confirmPassword.value;

        // Проверка имени
        if (!fullName) {
            error.textContent = 'Введите ваше имя.';
            return;
        }

        // Проверка совпадения паролей
        if (body.password !== passwordConfirm) {
            error.textContent = 'Пароли не совпадают!';
            confirmPassword.focus();
            return;
        }

        body.fullName = fullName;
    }

    submitBtn.disabled = true;

    try {
        const result = await api(
            mode === 'register'
                ? '/auth/register'
                : '/auth/login',
            'POST',
            body
        );

        localStorage.setItem('token', result.token);
        localStorage.setItem('role', result.role);
        localStorage.setItem('fullName', result.fullName);
        localStorage.setItem('hasAccount', '1');

        window.location.href = 'index.html';

    } catch (e) {
        error.textContent = e.message;

    } finally {
        submitBtn.disabled = false;
    }
});

// Google пока не подключён

document.getElementById('googleBtn').addEventListener('click', () => {
    document.getElementById('authError').textContent =
        'Вход через Google пока не подключён.';
});

// Гостевой доступ

guestLink.addEventListener('click', () => {
    localStorage.removeItem('token');
    localStorage.removeItem('role');
    localStorage.removeItem('fullName');
});

// Первоначальная настройка

updateAuthMode();
