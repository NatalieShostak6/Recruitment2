#!/usr/bin/env bash
# Демонстрація Лаб. 03 (Vacancy Catalog API): фільтрація й сортування, пагінація, 400/404/409.
# Запуск (Git Bash), коли працює AppHost або API:  bash scripts/demo-lab03.sh [base-url]
B=${1:-https://localhost:7171}
J='Content-Type: application/json'
H=$(mktemp)
req() { # method path [body]
  local m=$1 p=$2 d=$3
  if [ -n "$d" ]; then out=$(curl -sk -X "$m" "$B$p" -H "$J" -d "$d" -w '\n%{http_code}' -D "$H")
  else out=$(curl -sk -X "$m" "$B$p" -w '\n%{http_code}' -D "$H"); fi
  code=$(echo "$out" | tail -1); body=$(echo "$out" | sed '$d')
  echo "== $m $p -> $code"; echo "$body" | head -c 700; echo
}

echo "##### ПАГІНАЦІЯ: totalCount — усі записи в БД, а не на сторінці"
req GET "/api/vacancies?page=2&pageSize=5"
grep -i -E '^(x-total|link)' "$H"

echo "##### ФІЛЬТРАЦІЯ Й СОРТУВАННЯ (у SQL)"
req GET "/api/vacancies?workMode=Remote&sortBy=salary&sortDir=desc&pageSize=3"
req GET "/api/vacancies?skill=Docker&isOpen=true"
req GET "/api/companies?sortBy=openVacancies&sortDir=desc"
req GET "/api/skills/11/vacancies?minLevel=Advanced"
req GET "/api/vacancies?page=0&sortBy=password"

echo "##### СТВОРЕННЯ: 201 + Location, повтор того самого slug -> 409"
V='{"companyId":1,"departmentId":1,"title":"Middle .NET Developer","slug":"demo-middle-dotnet","workMode":"Remote","salaryMin":3000,"salaryMax":4000,"skills":[{"skillId":1,"requiredLevel":"Advanced"}]}'
req POST /api/vacancies "$V"
LOC=$(grep -i '^location' "$H" | tr -d '\r' | awk '{print $2}'); echo "Location: $LOC"
ID=${LOC##*/}
req POST /api/vacancies "$V"

echo "##### ВАЛІДАЦІЯ: 400 з помилками по полях"
req POST /api/vacancies '{"companyId":1,"title":"","slug":"empty-title"}'
req POST /api/vacancies '{"companyId":1,"title":"Valid title","slug":"Not A Slug","salaryMin":5000,"salaryMax":100}'
req POST /api/vacancies '{"companyId":99,"title":"Valid title","slug":"no-company"}'

echo "##### 404 і бізнес-правила сутності (409)"
req GET /api/vacancies/999999
req POST "/api/vacancies/$ID/publish"
req POST "/api/vacancies/$ID/publish"
req POST "/api/vacancies/$ID/skills" '{"skillId":1,"requiredLevel":"Expert"}'
req DELETE /api/companies/1

echo "##### ПРИБИРАННЯ: м'яке видалення демо-вакансії"
req DELETE "/api/vacancies/$ID"
rm -f "$H"
