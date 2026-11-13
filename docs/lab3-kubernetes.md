# Лабораторная №3. Библиотека в Kubernetes

Minikube разворачивает 13 API, фронтенд Nginx и PostgreSQL в пространстве имён `library`. У каждого API есть Dockerfile и свои [манифесты Deployment и Service](../k8s/backend). Общие переменные задаёт [ConfigMap](../k8s/configmap.yaml), а порты, probes, ограничения ресурсов и ссылки на Secret добавляет [общий патч](../k8s/backend-settings.yaml). Kustomize собирает ресурсы в один набор.

Сервисы доступны внутри кластера по DNS-именам, например `http://catalog:8080`. Nginx берёт адрес DNS-сервера из окружения Pod и сохраняет маршруты фронтенда `/backend/{service}/…`. PostgreSQL использует отдельный PVC. У Loans, Reservations и Notifications свои PVC для SQLite. Эти три API работают с одной репликой и обновляются по стратегии `Recreate`.

## Развёртывание

Открой Docker Desktop. В PowerShell из корня проекта запусти кластер.

```powershell
minikube start -p library-lab3 --driver=docker
kubectl --context library-lab3 wait --for=condition=Ready node/library-lab3 --timeout=120s
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Start-LibraryKubernetes.ps1
```

Скрипт собирает недостающие образы, загружает их в Minikube, создаёт namespace и Secret, ждёт готовности PostgreSQL и применяет `k8s/` через Kustomize. Он заполняет базы кластера демонстрационными книгами, экземплярами и профилями через API. Для сборки образов после изменения кода передай `-Build`. Если нужные образы уже загружены в кластер, передай `-SkipImageLoad`.

Пароль PostgreSQL, ключ JWT и ключ внутренних запросов генерируются локально и передаются через `library-secrets`. Настройки входа демопрофилей хранятся в `library-demo`. Локальные файлы подготовки находятся в игнорируемой папке `.run/kubernetes/`.

Оставь следующую команду запущенной в отдельном терминале и открой [библиотеку из Kubernetes](http://127.0.0.1:5180/).

```powershell
kubectl --context library-lab3 -n library port-forward --address 127.0.0.1 svc/frontend 5180:80
```

## Проверка и развёртывание в GitHub Actions

[Library CI/CD](../.github/workflows/library-ci-cd.yml) запускается при пуше в `master`, при pull request в `master` и вручную через **Actions → Library CI/CD → Run workflow**.

1. **CI.** На Ubuntu собираются Docker-образы, запускается Docker Compose с чистой базой и выполняется [сквозной тест](../Test-Integration.ps1). Он проверяет API всех 13 сервисов и сценарии регистрации, бронирования, выдачи, оплаты и других операций.
2. **CD.** Если тест прошёл, Compose останавливается, а те же образы развёртываются в Minikube. Проверка открывает фронтенд и опрашивает все 13 API через Nginx. Она также проверяет наличие книг в каталоге и демопрофиля администратора.

Кластер создаётся на временной машине GitHub и удаляется после проверки. Секреты генерируются на этой машине для тестовых баз. Для запуска на своём компьютере используй команды из раздела «Развёртывание».

## Проверка на защите

1. Покажи Deployments, Pods, Services, PVC и метаданные Secrets.

   ```powershell
   kubectl --context library-lab3 -n library get 'deployments,pods,services,pvc'
   kubectl --context library-lab3 -n library get 'configmap,secret'
   kubectl --context library-lab3 -n library describe deployment catalog
   kubectl --context library-lab3 -n library logs deployment/catalog --tail=20
   ```

2. Во втором терминале выполни запросы к приложению через Nginx.

   ```powershell
   Invoke-RestMethod http://127.0.0.1:5180/backend/catalog/ready
   (Invoke-RestMethod 'http://127.0.0.1:5180/backend/catalog/api/books?pageSize=3').items
   Invoke-RestMethod http://127.0.0.1:5180/backend/loans/ready
   ```

   В браузере войди как **Мария Соколова** и забронируй свободную книгу. Затем войди как **Ирина Волкова** и в **Рабочее место → Выдача и возврат** найди бронь. Нажми **Подготовить к выдаче**, выбери экземпляр, затем нажми **Пользователь забрал книгу** и подтверди выдачу. После входа под Марией проверь **Мои выдачи** и всплывающее уведомление о выдаче.

3. Увеличь количество реплик Catalog до трёх и проверь доступность каталога.

   ```powershell
   kubectl --context library-lab3 -n library scale deployment/catalog --replicas=3
   kubectl --context library-lab3 -n library rollout status deployment/catalog --timeout=180s
   kubectl --context library-lab3 -n library get pods -l app=catalog
   (Invoke-RestMethod 'http://127.0.0.1:5180/backend/catalog/api/books?pageSize=1').totalCount
   ```

4. Удали один Pod Catalog по имени из списка и проверь восстановление.

   ```powershell
   $pod = kubectl --context library-lab3 -n library get pods -l app=catalog -o name | Select-Object -First 1
   kubectl --context library-lab3 -n library delete $pod
   kubectl --context library-lab3 -n library rollout status deployment/catalog --timeout=180s
   kubectl --context library-lab3 -n library wait --for=condition=Ready pod -l app=catalog --timeout=180s
   kubectl --context library-lab3 -n library get pods -l app=catalog
   (Invoke-RestMethod 'http://127.0.0.1:5180/backend/catalog/api/books?pageSize=1').totalCount
   ```

   В списке снова должны быть три готовых Pod, один из них с новым именем. Количество книг остаётся прежним, поскольку реплики используют общую базу Catalog в PostgreSQL.
