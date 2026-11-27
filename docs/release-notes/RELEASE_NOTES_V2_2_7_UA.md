# Network Manager Desktop v2.2.7 — Compile Fix

Виправлено CS1503 у NetworkScannerForm.cs, рядок 121: виклик `L(..., theme, 8.5f)` передавав `float`, хоча параметр `size` у `L(string, Theme, int, bool)` має тип `int`. Замінено на `L(..., theme, 9)`.

Усі інші файли вихідного проєкту v2.2.6 збережено, крім оновленої версії в csproj. Налаштування й дані користувача не змінювалися.

Перевірено точну заміну й цілісність ZIP. Повну компіляцію WinForms у Windows/.NET SDK у цьому середовищі не виконано.

## Збірка
Розпакувати архів, у папці NetworkManagerDesktop запустити BUILD_EXE.bat.
