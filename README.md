# Список задач — Docker, PostgreSQL и GitHub Actions

Приложение на C# (ASP.NET Core, .NET 10). Пользователь добавляет задачи, отмечает выполнение и удаляет записи через веб-страницу. Приложение выполняет SQL-запросы к PostgreSQL 17 через Npgsql. Приложение и СУБД работают в отдельных контейнерах.

## 1. Запуск на компьютере

Нужен Docker Desktop с поддержкой Linux-контейнеров и Docker Compose. Самостоятельно устанавливать .NET и PostgreSQL не требуется.

1. Распакуйте архив. Откройте папку TaskBoard: в ней должны находиться Dockerfile, compose.yaml и README.md.
2. Запустите Docker Desktop и дождитесь его готовности.
3. В адресной строке Проводника введите `powershell` и нажмите Enter.
4. В открывшемся PowerShell выполните:

```powershell
Copy-Item .env.example .env
docker compose up -d --build
```

Первую команду выполняйте только при первом запуске: она создаёт файл настроек. В .env можно заменить демонстрационный пароль на другой из букв, цифр и подчёркиваний до создания базы.

5. Дождитесь завершения загрузки образов и сборки. Откройте http://localhost:5313.
6. Добавьте задачи «Подготовить отчёт», «Проверить базу данных». Одну отметьте выполненной.
7. Проверьте контейнеры:

```powershell
docker compose ps
```

Должны работать app и db. У базы появится статус healthy.

Если порт 5313 занят, измените APP_PORT в .env, например на 5314, повторите `docker compose up -d` и откройте новый порт.

## 2. База данных и проверка взаимодействия

Контейнер PostgreSQL при первом запуске создаёт пользователя taskboard и базу taskboard. При старте приложение создаёт таблицу tasks, если её ещё нет.

| Поле | Тип | Назначение |
| --- | --- | --- |
| id | integer, identity, primary key | Номер задачи |
| title | varchar(200), not null | Название |
| is_done | boolean, not null | Признак выполнения |
| created_at | timestamptz, not null | Дата создания |

В том же PowerShell выполните:

```powershell
docker compose exec db psql -U taskboard -d taskboard -c "SELECT id, title, is_done, created_at FROM tasks ORDER BY id;"
```

В результате должны появиться задачи с веб-страницы. Значение t в is_done означает выполненную задачу, f — невыполненную.

Проверка обратного направления — добавление записи SQL-запросом:

```powershell
docker compose exec db psql -U taskboard -d taskboard -c "INSERT INTO tasks(title) VALUES ('Task from SQL');"
```

Обновите страницу браузера: появится Task from SQL. Удалите эту запись через страницу и снова выполните SELECT — запись исчезнет.

Проверка сохранения данных после удаления и повторного создания контейнеров:

```powershell
docker compose down
docker compose up -d
```

Обновите страницу: оставшиеся задачи сохранятся. Они находятся в томе pgdata. Команда `docker compose down -v` удаляет этот том вместе с данными; для обычной остановки используйте down без -v.

Для просмотра журналов:

```powershell
docker compose logs app
docker compose logs db
```

Если после первого запуска поменять пароль в .env, пользователь в существующей базе автоматически не изменится. Верните исходный пароль либо измените его в PostgreSQL. Удалять том для этого не требуется.

## 3. Загрузка проекта на GitHub

Создайте отдельный репозиторий taskboard-docker. Ветка — main. Не загружайте .env: он исключён через .gitignore.

Проще всего использовать GitHub Desktop: File → Add local repository → выбрать папку TaskBoard. Если она ещё не является репозиторием, нажать Create a repository here. Назначить текущей ветке имя main, создать первый commit и нажать Publish repository. Проверьте, что в корне GitHub видны Dockerfile, compose.yaml, src и .github/workflows/ci-cd.yml. Не загружайте только zip: GitHub Actions должен видеть распакованные файлы, включая скрытую папку .github.

Альтернатива через PowerShell при установленном Git (в последней команде замените ВАШ_ЛОГИН):

```powershell
git init
git add .
git commit -m "Add task board with Docker and PostgreSQL"
git branch -M main
git remote add origin https://github.com/ВАШ_ЛОГИН/taskboard-docker.git
git push -u origin main
```

На GitHub откройте Actions → Build, test, publish and deploy. Дождитесь зелёных test и publish. При необходимости разрешите Actions в Settings → Actions → General. Организационные ограничения на запись пакетов могут потребовать настройки у владельца организации.

## 4. Как устроен конвейер

При pull request в main выполняется проверка. При push в main выполняются проверка и публикация. Также доступна кнопка Run workflow.

1. test собирает Docker-образ и запускает его вместе с PostgreSQL на временном GitHub runner.
2. tests/smoke.py проверяет доступность базы через приложение, отклонение пустого и слишком длинного названия, добавление, чтение, изменение, удаление и ответ для отсутствующей задачи. Для собственных тестовых записей выполняется очистка.
3. publish запускается только после успешного test и отправляет образ в GitHub Container Registry: ghcr.io/владелец/репозиторий. Теги: latest и SHA коммита. Для входа применяется встроенный GITHUB_TOKEN.
4. deploy автоматически развёртывает опубликованную версию на подготовленном self-hosted runner, если DEPLOY_ENABLED=true. Без этой настройки этап пропускается. Публикация образа означает доставку образа; для демонстрации автоматического развёртывания выполните следующий раздел.

## 5. Автоматическое развёртывание (CD)

Нужен отдельный Linux-компьютер или сервер с Docker Compose и доступным портом 5313. Не используйте одновременно локальный compose.yaml и compose.deploy.yaml на одном порту.

1. На сервере создайте /opt/taskboard. Скопируйте туда compose.deploy.yaml и .env.example. Создайте из .env.example файл .env, задайте свой пароль. Пользователь runner должен иметь право читать этот каталог и выполнять Docker-команды. После создания базы пароль в .env должен совпадать с паролем её пользователя.
2. В репозитории откройте Settings → Actions → Runners → New self-hosted runner → Linux. Выполните на сервере команды, которые покажет GitHub. Добавьте runner метку taskboard и запустите его как службу. Назначайте runner только этому доверенному репозиторию: он выполняет код workflow.
3. Создайте environment taskboard в Settings → Environments. Для полностью автоматического запуска оставьте его без обязательного ручного подтверждения.
4. В Settings → Secrets and variables → Actions → Variables создайте переменную DEPLOY_ENABLED со значением true.
5. Сделайте изменение, commit и push в main либо запустите Run workflow для main.
6. В Actions должны завершиться test, publish и deploy. Откройте http://АДРЕС_СЕРВЕРА:5313. Этап deploy скачивает образ с тегом SHA именно текущего коммита, обновляет контейнер и проверяет /health.

Не включайте DEPLOY_ENABLED до готовности runner: иначе deploy будет ждать свободного исполнителя. На self-hosted runner запускается только deploy из main; проверки pull request выполняются на временном GitHub runner.

## 6. Что показать преподавателю

1. Dockerfile: сборка в SDK-образе, запуск в отдельном ASP.NET runtime-образе от непривилегированного пользователя.
2. docker compose ps: контейнер приложения и контейнер PostgreSQL.
3. Веб-страница: добавление и отметка выполнения задачи.
4. SELECT из tasks: те же данные в PostgreSQL.
5. Повторный запуск контейнеров: данные сохранились.
6. GitHub Actions: успешные test и publish; опубликованный образ в Packages. Для полной демонстрации автоматического развёртывания — успешный deploy и приложение на сервере.

Сохраните реальные скриншоты этих действий для отчёта.

## 7. Проверка и ограничения подготовленного проекта

В комплект входят исходники, Dockerfile, конфигурации Compose, конвейер и интеграционная проверка. Сборка C# в Release проверена: 0 ошибок, 0 предупреждений. Проверен синтаксис YAML, JavaScript и Python. Фактические результаты запуска Docker и GitHub Actions нужно получить при выполнении шагов выше: в среде подготовки Docker отсутствует. Репозиторий и runner автоматически не создавались, публикация и развёртывание ещё не выполнялись.

## Документация

- https://learn.microsoft.com/en-us/dotnet/core/docker/build-container
- https://docs.docker.com/compose/how-tos/startup-order/
- https://docs.github.com/en/actions/tutorials/publish-packages/publish-docker-images
- https://www.nuget.org/packages/Npgsql/10.0.0
