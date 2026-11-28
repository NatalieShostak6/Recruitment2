#!/usr/bin/env bash
# Демонстрація Лаб. 05 (платформа на .NET Aspire: Gateway + Aggregator + три мікросервіси).
# Спершу запустіть AppHost:  dotnet run --project src/Recruitment.AppHost
# Потім (Git Bash):          bash scripts/demo-lab05.sh            — повний сценарій
#                            bash scripts/demo-lab05.sh partial    — лише картка заявки (після Stop talent-profiles-api)
# Що показує: маршрути шлюзу, GET до кожного сервісу через Gateway (порт 5000) із заголовком X-Correlation-Id,
# POST/PUT/DELETE через Gateway, агреговану картку заявки й воронку вакансії, 404 ProblemDetails, свій
# X-Correlation-Id клієнта, виклик сервісу в обхід Gateway (для порівняння).
G=${GATEWAY:-http://localhost:5000}
DIRECT=${DIRECT:-https://localhost:7067}   # recruitment-api напряму (порт з його launchSettings)
H=$(mktemp)

req() { # method url [body]
  local m=$1 u=$2 d=$3 out
  out=$(printf '%s' "$d" | curl -sk -X "$m" "$u" -H 'Content-Type: application/json; charset=utf-8' \
        ${d:+--data-binary @-} -w '\n%{http_code} %{time_total}s' -D "$H" ${CID:+-H "X-Correlation-Id: $CID"})
  meta=$(echo "$out" | tail -1); body=$(echo "$out" | sed '$d')
  echo "== $m ${u#$G} -> $meta"
  grep -i -E '^(x-correlation-id|location):' "$H" | tr -d '\r'
  echo "$body" | head -c "${LIMIT:-500}"; echo
}

if [ "$1" = "partial" ]; then
  echo "##### ЧАСТКОВА ВІДПОВІДЬ: talent-profiles-api зупинено в Dashboard -> 200, interviews немає, є warnings"
  LIMIT=4000 CID="lab05-partial-$RANDOM" req GET "$G/api/aggregator/applications/1/full"
  echo; echo "Шукайте цей X-Correlation-Id у Dashboard -> Structured logs (warning від aggregator, error-span у Traces)."
  exit 0
fi

echo "##### ШЛЮЗ: перелік маршрутів (Order — пріоритет, менше = вище)"
LIMIT=2000 req GET "$G/"

echo "##### GET через Gateway до кожного мікросервісу (у кожній відповіді — X-Correlation-Id)"
req GET "$G/api/candidates/1"                       # recruitment-api (Лаб. 02)
req GET "$G/api/applications?vacancyId=1"           # recruitment-api
req GET "$G/api/hiring/vacancies/1"                 # recruitment-api, transform шляху -> /api/vacancies/1
req GET "$G/api/vacancies?page=1&pageSize=2"        # vacancy-catalog-api (Лаб. 03)
req GET "$G/api/companies/1"                        # vacancy-catalog-api
req GET "$G/api/resumes?limit=1"                    # talent-profiles-api (Лаб. 04)
req GET "$G/api/interview-notes?applicationId=1"    # talent-profiles-api

echo "##### ЗАПИС через Gateway: POST -> PUT -> DELETE кандидата"
EMAIL="lab05.demo.$RANDOM@example.com"
req POST "$G/api/candidates" "{\"email\":\"$EMAIL\",\"fullName\":\"Lab Five Demo\",\"source\":\"Website\"}"
ID=$(echo "$body" | grep -o '"id":[0-9]*' | head -1 | cut -d: -f2)
RV=$(echo "$body" | grep -o '"rowVersion":"[^"]*"' | cut -d'"' -f4)
req PUT "$G/api/candidates/$ID" "{\"fullName\":\"Lab Five Demo (updated)\",\"source\":\"Referral\",\"rowVersion\":\"$RV\"}"
req DELETE "$G/api/candidates/$ID"
req GET "$G/api/candidates/$ID"

echo "##### AGGREGATOR: картка заявки (Task.WhenAll: кандидат, вакансія з каталогу, співбесіди + резюме)"
LIMIT=4000 CID="lab05-demo-card-$RANDOM" req GET "$G/api/aggregator/applications/1/full"
echo "##### AGGREGATOR: воронка вакансії (усі три сервіси паралельно)"
LIMIT=1500 req GET "$G/api/aggregator/vacancies/1/pipeline"
echo "##### AGGREGATOR: неіснуюча заявка -> 404 ProblemDetails з correlationId і traceId"
req GET "$G/api/aggregator/applications/9999/full"

echo "##### ПОРІВНЯННЯ: той самий ендпоінт напряму, в обхід Gateway"
echo "(CorrelationId генерує вже сам сервіс; у логах немає записів gateway про маршрут, тривалість і розмір)"
req GET "$DIRECT/api/candidates/1"

rm -f "$H"
