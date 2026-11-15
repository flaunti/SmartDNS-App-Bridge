# SmartDNS App Bridge

Портативный клиент для Windows 10/11 x64. Направляет новые HTTPS-соединения выбранных доменов ChatGPT и Codex через ваш сервер [SmartDNS AI Gateway](https://github.com/flaunti/SmartDNS-AI-Gateway-Installer). Не меняет системный DNS, прокси или маршруты. Совместимость с zapret рассчитана на стандартные приоритеты WinDivert; zapret не требуется для работы.

[Скачать Windows x64 (.zip)](https://github.com/flaunti/SmartDNS-App-Bridge/releases/latest)

## Быстрый старт

1. Скачайте файл `SmartDNS-App-Bridge-v0.1.5-Windows-x64.zip` из раздела **Assets** и распакуйте его целиком.
2. Запустите `AppBridge.exe` и подтвердите запрос прав администратора: они нужны WinDivert. Требуется .NET Framework 4.8; Python и WinDivert уже в архиве.
3. В **Настройках** укажите публичный IPv4 своего шлюза и нажмите **Сохранить**. `203.0.113.42` — адрес для документации; замените его IP вашего шлюза. В клиенте адрес заранее не задан.
4. В **Журнале** нажмите **Проверить сервер**, затем включите мост. Если ChatGPT или Codex уже открыты, полностью перезапустите их, чтобы они создали новые соединения.

Мост использует TCP/443 и TLS passthrough. Сервер должен принимать исходный SNI для выбранных доменов, а приложения должны уметь разрешить их через рабочий DNS. Другие процессы продолжают работать по своим обычным маршрутам. Это не VPN.

По умолчанию настроены приложения `ChatGPT.exe` и `codex.exe` и домены `chatgpt.com`, `openai.com`, `oaistatic.com`, `oaiusercontent.com` с поддоменами. При добавлении домена в клиент добавьте его и в список на сервере. Необязательный запуск ChatGPT после готовности моста включается в настройках.

Крестик сворачивает окно в трей. Для полной остановки выберите **Выход** в меню трея. Если открыта старая версия, завершите её перед запуском новой.

## Сборка

GitHub Actions собирает EXE для Windows x64, запускает тесты и упаковывает ZIP. Для локальной сборки на Windows с Python и .NET Framework 4.8 Developer Pack:

```powershell
python tools/bootstrap_runtime.py
powershell -NoProfile -ExecutionPolicy Bypass -File engine/desktop/Build.ps1
python -m unittest discover -s engine/tests -v
python tools/package.py --output ../SmartDNS-App-Bridge-v0.1.5-Windows-x64.zip
```

Версии, URL и SHA-256 сторонних компонентов закреплены в `dependencies.json`. Собственный код под MIT; Python и WinDivert распространяются по своим лицензиям, которые включены в релиз. [Подробнее о движке](docs/ENGINE.md).
