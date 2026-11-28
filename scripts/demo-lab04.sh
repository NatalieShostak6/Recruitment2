#!/usr/bin/env bash
# Демонстрація Лаб. 04 (Talent Profiles API, Clean Architecture + CQRS + MongoDB).
# Запуск (Git Bash), коли працює AppHost або API:  bash scripts/demo-lab04.sh [base-url]
# Що показує: читання (курсор, $elemMatch, text-індекс, агрегації), 201 + Location, 400 ДО обробника,
# 400 від асинхронного валідатора, 409 конфлікт версій (ETag/If-Match), 409 дублікат ключа (unique-індекс),
# 400 правило домену, 404, 409 цілісність посилань, 204.
B=${1:-https://localhost:7174}
H=$(mktemp)
APP=$((RANDOM % 80000 + 10000))   # нова «заявка» на кожен запуск — демо можна повторювати
RESUME=650000000000000000001002   # резюме Андрія Бондаря з Лаб. 01

req() { # method path [body] [if-match]
  local m=$1 p=$2 d=$3 im=$4 out
  # Тіло йде через stdin: так кирилиця доходить у UTF-8 і в Git Bash на Windows.
  out=$(printf '%s' "$d" | curl -sk -X "$m" "$B$p" -H 'Content-Type: application/json; charset=utf-8' \
        ${im:+-H "If-Match: $im"} ${d:+--data-binary @-} -w '\n%{http_code}' -D "$H")
  code=$(echo "$out" | tail -1); body=$(echo "$out" | sed '$d')
  echo "== $m $p ${im:+[If-Match: $im] }-> $code"
  grep -i -E '^(etag|location|retry-after):' "$H" | tr -d '\r'
  echo "$body" | head -c 600; echo
}
etag() { grep -i '^etag:' "$H" | tr -d '\r' | awk '{print $2}'; }
note() { # round technical [recommendation]
  echo "{\"applicationId\":$APP,\"resumeId\":\"$RESUME\",\"vacancyId\":1,\"vacancyTitle\":\"Senior .NET Developer\",\"round\":$1,\"stage\":\"Technical\",\"interviewer\":{\"userId\":\"u-101\",\"displayName\":\"Тарас Гнатюк\",\"role\":\"Tech Lead\"},\"scores\":{\"technical\":$2,\"communication\":8},\"recommendation\":\"${3:-Hire}\"}"
}

echo "##### ЧИТАННЯ: курсорна пагінація, \$elemMatch, повнотекстовий пошук, агрегації"
req GET "/api/resumes?limit=2"
req GET "/api/resumes?skill=C%23&minYears=6"
req GET "/api/resumes?search=%D0%BC%D1%96%D0%BA%D1%80%D0%BE%D1%81%D0%B5%D1%80%D0%B2%D1%96%D1%81%D0%B8"
req GET "/api/resumes/stats/top-skills?limit=3"
req GET "/api/interview-notes/stats/by-vacancy"

echo "##### ВАЛІДАЦІЯ ДО ОБРОБНИКА: оцінка 15 -> 400 (у лозі: 'handler was NOT executed', жодного insert)"
req POST /api/interview-notes "$(note 1 15)"

echo "##### СТВОРЕННЯ: 201 + Location з рядковим ObjectId; повтор того ж раунду -> 400 (асинхронний валідатор)"
req POST /api/interview-notes "$(note 1 8)"
ID=$(grep -i '^location' "$H" | tr -d '\r' | awk '{print $2}'); ID=${ID##*/}
req POST /api/interview-notes "$(note 1 8)"

echo "##### КОНФЛІКТ ВЕРСІЙ: ETag з GET -> PUT з If-Match (200) -> той самий If-Match ще раз (409)"
req GET "/api/interview-notes/$ID"
V=$(etag)
UPDATE='{"round":1,"stage":"Final","scores":{"technical":9,"culture":9},"recommendation":"StrongHire"}'
req PUT "/api/interview-notes/$ID" "$UPDATE" "$V"
req PUT "/api/interview-notes/$ID" "$UPDATE" "$V"

echo "##### ДУБЛІКАТ КЛЮЧА: перенести нотатку на зайнятий раунд -> 409 від unique-індексу MongoDB"
req POST /api/interview-notes "$(note 2 7)"
ID2=$(grep -i '^location' "$H" | tr -d '\r' | awk '{print $2}'); ID2=${ID2##*/}
req PUT "/api/interview-notes/$ID2" '{"round":1,"stage":"Final","scores":{"technical":9},"recommendation":"Hire"}'

echo "##### ПРАВИЛО ДОМЕНУ (StrongHire з total < 8) -> 400; 404; некоректний ObjectId -> 400"
req PUT "/api/interview-notes/$ID2" '{"round":2,"stage":"Final","scores":{"technical":6},"recommendation":"StrongHire"}'
req GET /api/interview-notes/650000000000000000009999
req GET /api/interview-notes/not-an-object-id

echo "##### ЦІЛІСНІСТЬ ПОСИЛАНЬ: резюме з нотатками не видаляється -> 409"
req DELETE "/api/resumes/$RESUME"

echo "##### ПРИБИРАННЯ: видалення демо-нотаток -> 204"
req DELETE "/api/interview-notes/$ID"
req DELETE "/api/interview-notes/$ID2"
rm -f "$H"
