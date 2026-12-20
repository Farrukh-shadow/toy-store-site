"""Исправления сайта. Запуск из корня репозитория (папка toy-store-site):  python apply_fixes.py
Можно запускать повторно: уже применённые правки пропускаются."""
import re, sys, pathlib

root = pathlib.Path('.')
if not (root / 'server' / 'wwwroot').exists():
    sys.exit('Запусти скрипт из папки toy-store-site (там, где лежат server и db).')

def patch(path, rules):
    p = root / path
    if not p.exists():
        print(f'ПРОПУЩЕНО  {path}: файл не найден'); return
    text = p.read_text(encoding='utf-8')
    changed = False
    for name, marker, pattern, repl, flags in rules:
        if marker in text:
            print(f'  уже есть  {path}: {name}'); continue
        new, n = re.subn(pattern, repl, text, count=1, flags=flags)
        if n == 0:
            print(f'  НЕ НАЙДЕНО {path}: {name} (файл отличается, правь вручную)'); continue
        text, changed = new, True
        print(f'  исправлено {path}: {name}')
    if changed:
        p.write_text(text, encoding='utf-8', newline='')

S = 'server/'
W = 'server/wwwroot/'

patch(S + 'Program.cs', [
    ('главная страница "/" открывает welcome.html', 'Results.Redirect("/welcome.html")',
     r'app\.MapControllers\(\);', 'app.MapControllers();\napp.MapGet("/", () => Results.Redirect("/welcome.html"));', 0),
    ('убрана авто-выдача index.html на "/"', 'NO_USE_DEFAULT_FILES',
     r'app\.UseDefaultFiles\(\);[ \t]*', '// NO_USE_DEFAULT_FILES', 0),
])

patch(W + 'js/api.js', [
    ('адрес API (без ngrok на порту 5238)', "location.port === '5238'",
     r"^const API_HOST = .*$",
     "const API_HOST = location.port === '5238' ? '' : 'https://matriarch-oversweet-climate.ngrok-free.dev';",
     re.M),
    ('выход сохраняет признак «уже регистрировался»', 'function clearSession',
     r"function logout\(\) \{.*?\n\}",
     "function clearSession() {\n    const had = localStorage.getItem('hasAccount');\n    localStorage.clear();\n    if (had) localStorage.setItem('hasAccount', had);\n}\n\n"
     "function logout() {\n    clearSession();\n    location.href = 'login.html?mode=login';\n}", re.S),
])

patch(W + 'js/auth.js', [
    ('запоминаем, что аккаунт есть', "setItem('hasAccount'",
     r"(localStorage\.setItem\('fullName', result\.fullName\);)",
     r"\1\n        localStorage.setItem('hasAccount', '1');", 0),
    ('гость не стирает признак аккаунта', 'clearSession();',
     r"(querySelector\('\.guest-link'\)\.addEventListener\('click', \(\) => \{\s*)localStorage\.clear\(\);",
     r"\1clearSession();", 0),
])

patch(W + 'welcome.html', [
    ('автопереход: токен -> каталог, был аккаунт -> вход', "hasAccount",
     r"</body>",
     "<script>\n"
     "    // Уже вошли ранее -> сразу каталог; регистрировались на этом устройстве -> окно входа\n"
     "    if (localStorage.getItem('token')) location.replace('index.html');\n"
     "    else if (localStorage.getItem('hasAccount')) location.replace('login.html?mode=login');\n"
     "</script>\n</body>", 0),
    ('кнопка «Регистрация»', '>Регистрация<',
     r">\s*Авторизоваться\s*<", ">Регистрация<", 0),
])

patch(W + 'login.html', [
    ('гость идёт в каталог', 'href="index.html" class="guest-link"',
     r'href="welcome\.html"(\s+class="guest-link")', r'href="index.html"\1', 0),
])

patch(W + 'index.html', [
    ('кнопка «Выйти» в шапке', 'id="logoutLink"',
     r'(<a href="cart\.html" id="cartLink">.*?</a>)', r'\1\n                <a href="#" id="logoutLink" hidden>Выйти</a>', re.S),
])

patch(W + 'js/catalog.js', [
    ('убран дубль const $ (он уже есть в api.js)', 'NO_DUP_DOLLAR',
     r"^const \$ = id => document\.getElementById\(id\);[ \t]*\r?\n", "// NO_DUP_DOLLAR\n", re.M),
    ('убран дубль money (он уже есть в api.js)', 'NO_DUP_MONEY',
     r"function money\(value\) \{.*?\n\}\r?\n", "// NO_DUP_MONEY\n", re.S),
    ('кнопка «Выйти» работает', 'logoutLink',
     r"function updateHeader\(\) \{",
     "function updateHeader() {\n    const logoutLink = $('logoutLink');\n    if (logoutLink) {\n"
     "        logoutLink.hidden = (localStorage.getItem('role') || 'guest') === 'guest';\n"
     "        logoutLink.onclick = event => { event.preventDefault(); logout(); };\n    }\n", 0),
])
print('\nГотово. Останови сервер (Ctrl+C), запусти снова: cd server, dotnet run, и открой http://localhost:5238')
