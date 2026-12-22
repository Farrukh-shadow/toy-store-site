"""Исправление поиска товаров. Запуск из корня репозитория (папка toy-store-site):  python apply_search_fix.py
Можно запускать повторно."""
import re, sys, pathlib

root = pathlib.Path('.')
if not (root / 'server' / 'Controllers').exists():
    sys.exit('Запусти скрипт из папки toy-store-site (там, где лежат server и db).')

HELPER = r'''using Microsoft.EntityFrameworkCore;
using ToyStore.Api.Models;

namespace ToyStore.Api.Infrastructure;

/// <summary>
/// Поиск товаров: регистронезависимый, по названию, артикулу, бренду и категории; несколько слов = все должны найтись.
/// Сравнение выполняется в приложении, поэтому результат не зависит от локали и коллации PostgreSQL
/// (ILIKE и lower() в БД с «C»-локалью не понимают кириллицу).
/// </summary>
public static class ProductSearch
{
    public static async Task<IQueryable<Product>> ApplyAsync(IQueryable<Product> q, string? search)
    {
        var tokens = Tokenize(search);
        if (tokens.Length == 0) return q;

        var rows = await q.Select(p => new
        {
            p.Id,
            p.Name,
            p.Sku,
            Brand = p.Brand.Name,
            Category = p.Category.Name
        }).ToListAsync();

        var ids = rows
            .Where(r => Matches(r.Name + " " + r.Sku + " " + r.Brand + " " + r.Category, tokens))
            .Select(r => r.Id)
            .ToList();

        return q.Where(p => ids.Contains(p.Id));
    }

    public static string[] Tokenize(string? search) =>
        (search ?? "").Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(Normalize).Where(t => t.Length > 0).ToArray();

    public static bool Matches(string text, string[] tokens)
    {
        var t = Normalize(text);
        return tokens.All(token => t.Contains(token, StringComparison.Ordinal));
    }

    // нижний регистр и «ё» = «е»
    public static string Normalize(string s) => s.Trim().ToLowerInvariant().Replace('ё', 'е');
}

/// <summary>Поиск пользователей (админка): по email и имени, без учёта регистра, несколько слов = все должны найтись.</summary>
public static class UserSearch
{
    public static async Task<IQueryable<User>> ApplyAsync(IQueryable<User> q, string? search)
    {
        var tokens = ProductSearch.Tokenize(search);
        if (tokens.Length == 0) return q;

        var rows = await q.Select(u => new { u.Id, u.Email, u.FullName }).ToListAsync();
        var ids = rows
            .Where(r => ProductSearch.Matches(r.Email + " " + r.FullName, tokens))
            .Select(r => r.Id)
            .ToList();

        return q.Where(u => ids.Contains(u.Id));
    }
}
'''

def rw(path, rules):
    p = root / path
    if not p.exists():
        print(f'ПРОПУЩЕНО  {path}: файл не найден'); return
    raw = p.read_bytes().decode('utf-8'); bom = raw.startswith('\ufeff'); raw = raw.lstrip('\ufeff')
    crlf = '\r\n' in raw; text = raw.replace('\r\n', '\n'); changed = False
    for name, marker, pattern, repl, flags in rules:
        if marker in text:
            print(f'  уже есть  {path}: {name}'); continue
        new, n = re.subn(pattern, lambda m, r=repl: m.expand(r), text, count=1, flags=flags)
        if n == 0:
            print(f'  НЕ НАЙДЕНО {path}: {name} (файл отличается, нужна ручная правка)'); continue
        text, changed = new, True
        print(f'  исправлено {path}: {name}')
    if changed:
        if crlf: text = text.replace('\n', '\r\n')
        p.write_bytes((('\ufeff' if bom else '') + text).encode('utf-8'))

# 1) новый класс поиска
helper_path = root / 'server/Infrastructure/ProductSearch.cs'
helper_path.parent.mkdir(parents=True, exist_ok=True)
helper_path.write_text(HELPER, encoding='utf-8')
print('  записано   server/Infrastructure/ProductSearch.cs')

# 2) контроллеры: убираем ILIKE/Collate, подключаем поиск в приложении
SEARCH_BLOCK = r'[ \t]*if \(!string\.IsNullOrWhiteSpace\(search\)\)\s*\{.*?\n[ \t]*\}\n'
for ctrl in ('CatalogController', 'AdminProductsController'):
    rw(f'server/Controllers/{ctrl}.cs', [
        ('using Infrastructure', 'using ToyStore.Api.Infrastructure;',
         r'using ToyStore\.Api\.Models;', 'using ToyStore.Api.Infrastructure;\nusing ToyStore.Api.Models;', 0),
        ('старый поиск (ILIKE) удалён', 'ProductSearch.ApplyAsync', SEARCH_BLOCK, '', re.S),
        ('поиск через ProductSearch', 'ProductSearch.ApplyAsync(q, search)',
         r'(\n[ \t]*if \(ageGroupId != null\)[^\n]*\n)', r'\1        q = await ProductSearch.ApplyAsync(q, search);\n', 0),
    ])

# 3) сайт: при ошибке сервера показываем настоящую ошибку, а не выдуманные демо-товары
rw('server/wwwroot/js/catalog.js', [
    ('ошибка сервера вместо демо-товаров', 'has(\'demo\')',
     r"// Используем демонстрационные данные, если API недоступно\.",
     "// Демо-данные только при ?demo=1, иначе показываем настоящую ошибку сервера\n"
     "        if (!new URLSearchParams(location.search).has('demo')) {\n"
     "            currentProducts = [];\n"
     "            $('catalogInfo').textContent = 'Не удалось загрузить товары';\n"
     "            grid.textContent = 'Ошибка: ' + error.message;\n"
     "            renderPagination(0);\n"
     "            return;\n"
     "        }\n", 0),
])
rw('server/Controllers/AdminController.cs', [
    ('using Infrastructure', 'using ToyStore.Api.Infrastructure;',
     r'using ToyStore\.Api\.Models;', 'using ToyStore.Api.Infrastructure;\nusing ToyStore.Api.Models;', 0),
    ('старый поиск пользователей (ILIKE) удалён', 'UserSearch.ApplyAsync', SEARCH_BLOCK, '', re.S),
    ('поиск пользователей через UserSearch', 'UserSearch.ApplyAsync(query, search)',
     r'(\n[ \t]*if \(roleId != null\)\s*\n[ \t]*query = query\.Where\(u => u\.RoleId == roleId\);\n)',
     r'\1        query = await UserSearch.ApplyAsync(query, search);\n', 0),
])

print('\nГотово. Останови сервер (Ctrl+C) и запусти заново: cd server, dotnet run')
