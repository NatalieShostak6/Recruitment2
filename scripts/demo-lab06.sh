#!/usr/bin/env bash
# Демонстрація Лаб. 06: кеш L1 (пам'ять) → L2 (Redis) → БД, інвалідація при зміні, gRPC між Aggregator і сервісами.
# Спершу запустіть AppHost:  dotnet run --project src/Recruitment.AppHost
# Потім (Git Bash):
#   bash scripts/demo-lab06.sh            — кеш сервісу, інвалідація, gRPC-агрегатор і кеш агрегатів
#   bash scripts/demo-lab06.sh l2         — L1 прострочено (30 с), L2 (Redis) ще живий → HIT-L2
#   bash scripts/demo-lab06.sh redis      — Redis зупинено: сервіси працюють (L1 → БД), health = Degraded
#   bash scripts/demo-lab06.sh bench [N]  — HTTP проти gRPC: N послідовних запитів картки кожним транспортом (типово 50)
#   bash scripts/demo-lab06.sh load [N] [P] — те саме під навантаженням: N запитів, P паралельних клієнтів (300, 20)
# Заголовок X-Cache показує, звідки відповідь: <сімейство>=HIT-L1 | HIT-L2 | MISS (з бази) | BYPASS | STALE.
# Кожен запит має свій X-Correlation-Id — його можна знайти в Dashboard (Structured logs / Traces) і в
# src/<сервіс>/logs/*.json: з ним видно SQL-запити першого читання й їх відсутність у повторних.
G=${GATEWAY:-http://localhost:5000}
CATALOG=${CATALOG:-https://localhost:7171}   # vacancy-catalog-api напряму (health)
AGG=${AGG:-https://localhost:7290}           # aggregator напряму (health)
VAC=${VAC:-1}                                # вакансія каталогу
APP=${APP:-1}                                # заявка (Hiring)
H=$(mktemp); T=$(mktemp)
RUN=${RUN:-lab06-$RANDOM}

req() { # method url [body] — статус, час, X-Cache; тіло — якщо SHOW=1
  local m=$1 u=$2 d=$3 out
  out=$(printf '%s' "$d" | curl -sk -X "$m" "$u" -H 'Content-Type: application/json; charset=utf-8' \
        ${d:+--data-binary @-} -w '\n%{http_code} %{time_total}s' -D "$H" ${XH:+-H "$XH"} ${XT:+-H "$XT"} \
        ${CID:+-H "X-Correlation-Id: $CID"})
  meta=$(echo "$out" | tail -1); body=$(echo "$out" | sed '$d')
  echo "== $m ${u#$G} -> $meta  [${CID:-}] $(grep -i '^x-cache:' "$H" | tr -d '\r')"
  if [ -n "$SHOW" ]; then echo "$body" | head -c "${LIMIT:-400}"; echo; fi
}

sources() { # sources[] агрегованої відповіді: сервіс, ресурс, статус, мс, транспорт, кеш сервісу
  echo "$body" | grep -o '"sources":\[.*\]' | sed 's/},{/}\n  {/g; s/"sources":\[/  /; s/\]$//'
}

health() { # url — загальний статус і перевірка "cache" з /health (JSON ServiceDefaults)
  local j; j=$(curl -sk "$1/health")
  echo "$(echo "$j" | grep -o '^{"status":"[A-Za-z]*"' | cut -d'"' -f4) | $(echo "$j" | grep -o '{"name":"cache".*' | sed 's/}\]}$//; s/\\u002B/+/g; s/\\u003E/>/g')"
}

stats() { # file label — середнє, p50, p95 (мс)
  sort -n "$1" | awk -v l="$2" '{a[NR]=$1; s+=$1} END {printf "  %-6s n=%d  avg=%.1f ms  p50=%.1f ms  p95=%.1f ms\n", l, NR, s/NR, a[int(NR*0.5)+1], a[int(NR*0.95)]}'
}

case "$1" in
l2)
  echo "##### L2: статистика співбесід (talent-profiles-api): L1 — 30 с, L2 (Redis) — 5 хв"
  CID="$RUN-l2-1" req GET "$G/api/interview-notes/stats/by-vacancy"
  CID="$RUN-l2-2" req GET "$G/api/interview-notes/stats/by-vacancy"
  echo "... чекаємо 35 с: запис L1 прострочено, у Redis він ще є"; sleep 35
  CID="$RUN-l2-3" req GET "$G/api/interview-notes/stats/by-vacancy"
  CID="$RUN-l2-4" req GET "$G/api/interview-notes/stats/by-vacancy"
  exit 0 ;;
redis)
  R=$(docker ps --format '{{.Names}}' | grep -E '^redis-' | head -1)
  [ -z "$R" ] && { echo "Контейнер redis-* не запущено"; exit 1; }
  echo "##### REDIS ЗУПИНЕНО ($R): сервіси відповідають далі — L1 і база, без помилок"
  docker stop "$R" >/dev/null
  CID="$RUN-noredis-1" req GET "$G/api/vacancies/$VAC"
  CID="$RUN-noredis-2" req GET "$G/api/vacancies/$VAC"
  CID="$RUN-noredis-3" req PUT "$G/api/vacancies/$VAC/salary" "{\"salaryMin\":4000,\"salaryMax\":$((6000 + RANDOM % 900)),\"currency\":\"USD\"}"
  CID="$RUN-noredis-4" req GET "$G/api/vacancies/$VAC"
  CID="$RUN-noredis-5" req GET "$G/api/aggregator/applications/$APP/full"
  echo "health vacancy-catalog-api: $(health "$CATALOG")"
  echo "health aggregator:          $(health "$AGG")"
  echo "##### REDIS ЗАПУЩЕНО знову"
  docker start "$R" >/dev/null
  echo "... кожні 5 с — запит, що звертається до L2 (новий ключ списку), доки health не стане Healthy:"
  echo "    після паузи L2 (circuit breaker 15 с) сервіс пробує Redis знову й спершу виконує відкладені інвалідації"
  for i in $(seq 12); do
    sleep 5
    CID="$RUN-redis-back-$i" req GET "$G/api/vacancies?page=1&pageSize=$((5 + i))"
    h=$(health "$CATALOG"); echo "    health: ${h%% |*}"
    [ "${h%% |*}" = "Healthy" ] && break
  done
  CID="$RUN-redis-back-get" req GET "$G/api/vacancies/$VAC"
  echo "health vacancy-catalog-api: $(health "$CATALOG")"
  exit 0 ;;
bench)
  N=${2:-50}; URL="$G/api/aggregator/applications/$APP/full"
  echo "##### HTTP (REST, Лаб. 05) проти gRPC (Лаб. 06): картка заявки $APP, $N запитів кожним транспортом"
  echo "Cache-Control: no-cache — агрегат збирається щоразу (5 викликів сервісів); кеші сервісів працюють для обох."
  call() { curl -sk -o "$T.body" -w '%{time_total}\n' "$URL" -H "X-Aggregator-Transport: $1" -H 'Cache-Control: no-cache'; }
  for i in 1 2 3 4 5; do call grpc >/dev/null; call http >/dev/null; done   # прогрів (JIT, з'єднання)
  for t in grpc http; do : > "$T.$t.total"; : > "$T.$t.sum"; : > "$T.$t.max"; done; : > "$T.per"
  for i in $(seq "$N"); do
    for t in grpc http; do   # почергово — однакові умови для обох
      awk '{printf "%.1f\n", $1*1000}' <<<"$(call $t)" >> "$T.$t.total"
      read -r s m < <(grep -o '"elapsedMs":[0-9]*' "$T.body" | cut -d: -f2 | awk '{s+=$1; if ($1>m) m=$1} END {print s+0, m+0}')
      echo "$s" >> "$T.$t.sum"; echo "$m" >> "$T.$t.max"
      grep -o '{"service":[^}]*}' "$T.body" |
        sed 's/.*"resource":"\([^"]*\)".*"elapsedMs":\([0-9]*\).*"transport":"\([a-z]*\)".*/\3|\1|\2/' >> "$T.per"
    done
  done
  echo "Час відповіді Aggregator (curl, через Gateway):"; stats "$T.grpc.total" grpc; stats "$T.http.total" http
  echo "Сума тривалостей 5 викликів сервісів (sources[].elapsedMs):"; stats "$T.grpc.sum" grpc; stats "$T.http.sum" http
  echo "Найдовший виклик (критичний шлях паралельних гілок):"; stats "$T.grpc.max" grpc; stats "$T.http.max" http
  echo "Окремі виклики, середнє (мс): ресурс | gRPC | HTTP"
  awk -F'|' '{s[$2"|"$1]+=$3; n[$2"|"$1]++; r[$2]=1}
    END {for (k in r) printf "  %-40s %6.1f %6.1f\n", k, s[k"|grpc"]/n[k"|grpc"], s[k"|http"]/n[k"|http"]}' "$T.per" | sort
  exit 0 ;;
load)
  N=${2:-300}; P=${3:-20}; URL="$G/api/aggregator/applications/$APP/full"
  echo "##### НАВАНТАЖЕННЯ: $N запитів картки, $P паралельних клієнтів (кожен запит = 5 викликів сервісів)"
  echo "gRPC — один HTTP/2-канал на сервіс (мультиплексування); REST — пул HTTP/1.1-з'єднань (з'єднання на паралельний виклик)."
  run() { seq "$N" | xargs -P "$P" -I{} curl -sk -o /dev/null -w '%{time_total}\n' "$URL" \
            -H "X-Aggregator-Transport: $1" -H 'Cache-Control: no-cache' | awk '{printf "%.1f\n", $1*1000}'; }
  run grpc >/dev/null; run http >/dev/null   # прогрів: з'єднання, JIT, пули потоків
  for round in 1 2; do
    for t in grpc http; do
      start=$(date +%s%N); run $t > "$T.$t.load"; end=$(date +%s%N)
      awk -v n="$N" -v ms="$(( (end - start) / 1000000 ))" -v l="$t" -v r="$round" \
        'BEGIN {printf "  раунд %d %-5s за %5d ms = %6.1f запит/с\n", r, l, ms, n * 1000 / ms}'
      stats "$T.$t.load" "$t"
    done
  done
  exit 0 ;;
esac

echo "##### 1. КЕШ СЕРВІСУ: вакансія $VAC (vacancy-catalog-api, L1 5 хв + sliding 1 хв, L2 30 хв)"
echo "Зміна зарплати → інвалідація catalog:vacancy:$VAC → наступне читання з бази (MISS), повторні — з пам'яті (HIT-L1)"
SALARY=$((6000 + RANDOM % 900))
SHOW=1 LIMIT=300 CID="$RUN-put" req PUT "$G/api/vacancies/$VAC/salary" "{\"salaryMin\":4500,\"salaryMax\":$SALARY,\"currency\":\"USD\"}"
for i in 1 2 3; do CID="$RUN-get-$i" req GET "$G/api/vacancies/$VAC"; done
echo "salaryMax у відповіді: $(echo "$body" | grep -o '"salaryMax":[0-9.]*') (записано $SALARY)"
echo "Список вакансій (версія сімейства змінилась → нові ключі):"
CID="$RUN-list-1" req GET "$G/api/vacancies?page=1&pageSize=5"
CID="$RUN-list-2" req GET "$G/api/vacancies?page=1&pageSize=5"
echo "Довідник навичок (прогрівається на старті):"
CID="$RUN-skills" req GET "$G/api/skills"

echo; echo "##### 2. AGGREGATOR ЧЕРЕЗ gRPC: картка заявки $APP (5 паралельних gRPC-викликів, x-cache сервісів у sources[])"
SHOW= CID="$RUN-card-1" req GET "$G/api/aggregator/applications/$APP/full"; sources
CID="$RUN-card-2" req GET "$G/api/aggregator/applications/$APP/full"
echo "Cache-Control: no-cache — зібрати заново (і оновити кеш):"
XH='Cache-Control: no-cache' CID="$RUN-card-3" req GET "$G/api/aggregator/applications/$APP/full"; sources
echo "Те саме через REST-клієнти (Development, заголовок X-Aggregator-Transport: http):"
XH='Cache-Control: no-cache' XT='X-Aggregator-Transport: http' CID="$RUN-card-http" req GET "$G/api/aggregator/applications/$APP/full"; sources

echo; echo "##### 3. ПОДІЄВА ІНВАЛІДАЦІЯ АГРЕГАТІВ (Redis pub/sub): зміна вакансії в каталозі → картка STALE, воронка MISS"
CID="$RUN-pipe-1" req GET "$G/api/aggregator/vacancies/$VAC/pipeline"
CID="$RUN-pipe-2" req GET "$G/api/aggregator/vacancies/$VAC/pipeline"
CID="$RUN-put-2" req PUT "$G/api/vacancies/$VAC/salary" "{\"salaryMin\":4500,\"salaryMax\":$((SALARY + 1)),\"currency\":\"USD\"}"
CID="$RUN-pipe-3" req GET "$G/api/aggregator/vacancies/$VAC/pipeline"
CID="$RUN-card-4" req GET "$G/api/aggregator/applications/$APP/full"

echo; echo "##### 4. gRPC NOT_FOUND → 404, часткова відповідь — не кешується"
SHOW=1 CID="$RUN-404" req GET "$G/api/aggregator/applications/999999/full"

echo; echo "##### 5. HEALTH: стан кешу (L1, L2, pub/sub, частки попадань)"
echo "vacancy-catalog-api: $(health "$CATALOG")"
echo "aggregator:          $(health "$AGG")"
echo; echo "Метрики (Dashboard → Metrics): cache.hits, cache.misses, cache.hit_ratio, cache.invalidations,"
echo "rpc.client.duration (aggregator), rpc.server.duration (сервіси). Traces: aggregator → catalog.CatalogService/GetVacancy …"
rm -f "$H" "$T"*
