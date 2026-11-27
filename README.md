<div align="center">

<img src="docs/assets/icon.png" width="96" alt="Network Manager Desktop">

# Network Manager Desktop

**Мережеві профілі в один клік, сканер локальної мережі та історія сканувань для Windows.**

![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11%20x64-0078D6?logo=windows)
![.NET](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet)
![UI](https://img.shields.io/badge/UI-Windows%20Forms-2A9D8F)
![Version](https://img.shields.io/badge/version-2.3.1-2A9D8F)
![License](https://img.shields.io/badge/license-MIT-green)

[Можливості](#можливості) · [Встановлення](#встановлення) · [Збірка](#збірка-з-коду) · [Дані](#де-зберігаються-дані) · [Безпека](#безпека-та-приватність) · [English](#english)

</div>

<!-- Додайте скріншоти в docs/screenshots/ і розкоментуйте:
<p align="center">
  <img src="docs/screenshots/main-dark.png" width="49%" alt="Головне вікно, темна тема">
  <img src="docs/screenshots/scanner.png" width="49%" alt="Сканер мережі">
</p>
-->

Інструмент для сисадміна, який щодня перемикає ноутбук між різними мережами: офіс, серверна, обладнання клієнта, стенд. Замість ручного введення IP/маски/шлюзу/DNS ви зберігаєте профіль один раз і застосовуєте його одним кліком.

## Можливості

### Профілі
- Застосування статичної IPv4 (адреса, маска, шлюз, DNS) або DHCP до вибраного адаптера через `netsh`/PowerShell.
- Перевірка, що адресу й маску справді застосовано: повторні спроби до ~6 с з урахуванням DAD, незалежно від мови Windows.
- Обрані ★ завжди зверху, папки, кольорова смуга та іконка профілю, перетягування для зміни порядку, пошук.
- Архів профілів: дані не втрачаються, профіль можна відновити.
- Картка «Активний профіль» (`IP/префікс · gw`, клік копіює) і стан адаптера зі швидкістю лінку.

### Сканер мережі
- ICMP ping, TCP-порти (швидкий і розширений режими), reverse DNS.
- Виявлення «мовчазних» хостів через ARP (`SendARP`), MAC береться напряму.
- Виробник за MAC з **локально імпортованої** бази OUI.
- Карта підмережі (клік по клітинці виділяє пристрій), радар під час сканування.
- Кнопки швидкого відкриття HTTP/HTTPS/SSH/RDP для знайдених вузлів, власні назви й примітки, експорт CSV.
- Сканування лише вручну, з підтвердженням, до 1024 адрес за раз, з можливістю скасувати.

### Історія та інвентар
- Кожне сканування зберігається в профіль, до якого воно належить, а не до випадкової IP-адреси.
- Порівняння сканувань: які пристрої з'явилися, які зникли, що змінилося.
- Резервні копії робочого простору в ZIP.

### Інтерфейс
- Дві теми: **Graphite** (темна) і **Paper** (світла), а також режим «Як у Windows».
- Командна палітра **Ctrl+K**: застосувати профіль, DHCP, сканер, історія, налаштування.
- Компактний режим, робота з трею (кольорова крапка стану), одна копія програми.
- Адаптивні плитки параметрів адаптера, моноширинні IP/MAC, підтримка високого DPI.
- Живий ping шлюзу з графіком (вмикається вручну).

## Встановлення

1. Завантажте `NetworkManagerDesktop.exe` з розділу [Releases](../../releases).
2. Покладіть його в окрему папку, наприклад `D:\Tools\NetworkManager\`, бо поруч з'явиться папка даних.
3. Запустіть. Програма запитує права адміністратора (UAC), бо без них Windows не дозволяє змінювати параметри адаптера.

> [!NOTE]
> EXE не підписаний комерційним сертифікатом, тому SmartScreen або Smart App Control можуть попередити чи заблокувати запуск. Можна зібрати EXE самостійно з коду (див. нижче) і звірити SHA-256 з файлом `NetworkManagerDesktop.sha256.txt` у релізі.

**Вимоги:** Windows 10/11 x64. Встановлювати .NET не потрібно, EXE self-contained.

## Збірка з коду

Потрібен [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
git clone <url-цього-репозиторію>
cd <папка-репозиторію>
.\BUILD_EXE.bat
```

Результат: `publish\NetworkManagerDesktop.exe` (single-file, win-x64) і `publish\NetworkManagerDesktop.sha256.txt`.

Для розробки відкрийте `NetworkManagerDesktop.sln` у Visual Studio 2022 або Rider, або:

```powershell
dotnet build src/NetworkManagerDesktop/NetworkManagerDesktop.csproj -c Debug
```

Необов'язково: `scripts\SIGN_WITH_LOCAL_CERT.ps1` підписує зібраний EXE вашим сертифікатом Code Signing з `CurrentUser\My`.

## Структура репозиторію

```
├── src/NetworkManagerDesktop/   вихідний код (WinForms, .NET 8)
│   ├── MainForm.cs              головне вікно: профілі, плитки, трей, Ctrl+K
│   ├── NetworkScannerForm.cs    сканер: ping, порти, ARP, карта підмережі
│   ├── NetworkOps.cs            netsh/PowerShell, перевірка застосування IPv4
│   ├── WorkspaceStore.cs        JSON-сховище з атомарним записом і .bak
│   ├── Models.cs                профілі, знімок стану мережі, правила
│   ├── Theme.cs                 палітри Graphite / Paper
│   └── ...                      віджети, іконки, діалоги
├── scripts/                     службові PowerShell-скрипти
├── docs/                        історичні release notes, QA-чеклісти
├── BUILD_EXE.bat                збірка single-file EXE
└── CHANGELOG.md
```

## Де зберігаються дані

Усі дані (профілі, історія сканувань, реєстр пристроїв, OUI, налаштування, журнал помилок) лежать у папці **`NetworkManagerData`** поруч з EXE. Якщо папка програми доступна лише для читання, використовується `%LocalAppData%\NetworkManagerDesktop`. Дані зі старого розташування копіюються один раз автоматично, оригінал не змінюється.

JSON записується атомарно з копією `.bak`. Пошкоджений файл зберігається як `.corrupt-<час>`, а дані відновлюються з резервної копії.

## Безпека та приватність

- **Жодних запитів в інтернет.** Програма не має телеметрії, оновлень і завантажень. База OUI додається лише локальним файлом («Імпорт OUI»).
- Сканування, Ping, Tracert і живий ping шлюзу запускаються **тільки вручну**.
- Сканер нічого не змінює в мережевих налаштуваннях.
- Сканувати можна лише ті мережі, на які ви маєте дозвіл.

Про вразливості повідомляйте за інструкцією в [SECURITY.md](SECURITY.md).

## Історія змін

Див. [CHANGELOG.md](CHANGELOG.md). Старі release notes лежать у [docs/release-notes](docs/release-notes).

## Ліцензія

[MIT](LICENSE)

---

## English

**Network Manager Desktop** is a Windows Forms (.NET 8) tool for system administrators who frequently switch between networks. It offers:

- **one-click IPv4 profiles:** static or DHCP via `netsh`/PowerShell, with checks that the settings were actually applied;
- **a LAN scanner:** ping, TCP ports, ARP discovery, reverse DNS, a subnet map and vendor lookup from a local OUI file;
- **per-profile scan history** with scan comparison.

It makes **no internet requests**. All scans run only when you start them. Data is stored in `NetworkManagerData` next to the EXE. The UI is in Ukrainian.

To build it, install the .NET 8 SDK and run `BUILD_EXE.bat`. The output is `publish\NetworkManagerDesktop.exe`. The app requires administrator rights to change adapter settings.
