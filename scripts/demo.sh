#!/usr/bin/env bash
# Демонстрація для захисту: CRUD, 400/404/409, транзакція «найм» та її відкат.
# Запуск (Git Bash), коли AppHost працює:  bash scripts/demo.sh [base-url]
B=${1:-https://localhost:7067}
J='Content-Type: application/json'
H=$(mktemp)
req() { # method path [body]
  local m=$1 p=$2 d=$3
  if [ -n "$d" ]; then out=$(curl -sk -X "$m" "$B$p" -H "$J" -d "$d" -w '\n%{http_code}' -D "$H")
  else out=$(curl -sk -X "$m" "$B$p" -w '\n%{http_code}' -D "$H"); fi
  code=$(echo "$out" | tail -1); body=$(echo "$out" | sed '$d')
  echo "== $m $p -> $code"; echo "$body" | head -c 600; echo
}
req GET /swagger/v1/swagger.json >/dev/null; echo "swagger.json: $code"
req GET "/api/vacancies?onlyOpen=true"
req GET /api/applications/1
req GET /api/applications/999999
req GET "/api/applications?status=Rejected&pageSize=5"
req GET "/api/applications?pageSize=500"
req POST /api/candidates '{"email":"sean.obrien@example.com","fullName":"Sean O'"'"'Brien","source":"LinkedIn","profile":{"headline":"Dev; DROP TABLE Candidates;--","expectedSalary":3000,"currency":"EUR"}}'
grep -i '^location' "$H"
CID=$(echo "$body" | sed -E 's/.*"id":([0-9]+).*/\1/;q'); RV=$(echo "$body" | sed -E 's/.*"rowVersion":"([^"]+)".*/\1/')
req POST /api/candidates '{"email":"sean.obrien@example.com","fullName":"Duplicate","source":"Website"}'
req POST /api/candidates '{"email":"not-an-email","fullName":"X","source":"Fax"}'
req PUT /api/candidates/$CID "{\"fullName\":\"Sean O'Brien Jr\",\"source\":\"LinkedIn\",\"rowVersion\":\"$RV\"}"
req PUT /api/candidates/$CID "{\"fullName\":\"Stale update\",\"source\":\"LinkedIn\",\"rowVersion\":\"$RV\"}"
req POST /api/applications "{\"candidateId\":$CID,\"vacancyId\":8}"
req POST /api/applications "{\"candidateId\":$CID,\"vacancyId\":7}"
grep -i '^location' "$H"
AID=$(echo "$body" | sed -E 's/.*"id":([0-9]+).*/\1/;q')
req POST /api/applications "{\"candidateId\":$CID,\"vacancyId\":7}"
req POST /api/applications/$AID/status '{"status":"Hired"}'
req POST /api/applications/$AID/status '{"status":"Interview"}'
req DELETE /api/vacancies/7
echo "##### ROLLBACK DEMO: application 6 (Offer, offer Sent), vacancy 6 closed beforehand"
req PUT /api/vacancies/6 '{"title":"Frontend Developer (React)","companyName":"GreenCity Tech","departmentName":"Web","isOpen":false}'
req POST /api/applications/6/hire '{"note":"try to hire on closed vacancy"}'
req GET /api/applications/6
echo "##### HIRE OK"
req PUT /api/vacancies/6 '{"title":"Frontend Developer (React)","companyName":"GreenCity Tech","departmentName":"Web","isOpen":true}'
req POST /api/applications/6/hire '{"actor":"hr.director"}'
req POST /api/applications/6/hire '{}'
echo "##### HIRE with auto-reject (vacancy 7: application $AID vs 7)"
req POST /api/applications/$AID/status '{"status":"Screening"}'
req POST /api/applications/$AID/status '{"status":"Interview"}'
req POST /api/applications/$AID/offer '{"salary":5100,"currency":"USD","startDate":"2020-01-01"}'
req POST /api/applications/$AID/offer '{"salary":5100,"currency":"USD","startDate":"2027-02-01"}'
grep -i '^location' "$H"
req POST /api/applications/$AID/offer '{"salary":5100,"currency":"USD","startDate":"2027-02-01"}'
req POST /api/applications/$AID/hire '{}'
req GET /api/applications/7
req PUT /api/applications/7 '{"score":5}'
req DELETE /api/candidates/$CID
req DELETE /api/applications/999999
req GET /api/nope
