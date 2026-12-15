#!/usr/bin/env bash
# Show Azure costs from the Cost Management API (much faster than the portal).
#
#   infra/scripts/costs.sh [options]
#
#   --by rg|service|resource|type|meter|none  Group costs by this (default: rg)
#   --period mtd|last-month|week|billing-mtd  Time range (default: mtd)
#   --from YYYY-MM-DD --to YYYY-MM-DD         Custom range, inclusive; overrides --period
#   --daily                                   Break costs down by day
#   --rg NAME                                 Only costs in this resource group
#   --forecast                                Projected total for this calendar month
#                                             (actual so far + forecast; ignores --by)
#   -h, --help                                Show this help
#
# Cost data lags 8-24h, so today's spend won't show yet. The API is rate-limited,
# so running this many times in a row can return 429 errors.
#
# Needs: az (logged in) with Cost Management Reader or Reader on the subscription.
set -euo pipefail

usage() { sed -n '2,18p' "$0" | sed 's/^# \{0,1\}//'; exit "${1:-0}"; }
die() { echo "costs.sh: $*" >&2; exit 1; }

by="rg" period="mtd" from="" to="" daily=false scope_rg="" forecast=false

while [[ $# -gt 0 ]]; do
  case "$1" in
    --by)       by="${2:?--by needs a value}"; shift 2 ;;
    --period)   period="${2:?--period needs a value}"; shift 2 ;;
    --from)     from="${2:?--from needs a date}"; shift 2 ;;
    --to)       to="${2:?--to needs a date}"; shift 2 ;;
    --daily)    daily=true; shift ;;
    --rg)       scope_rg="${2:?--rg needs a resource group name}"; shift 2 ;;
    --forecast) forecast=true; shift ;;
    -h|--help)  usage ;;
    *)          echo "costs.sh: unknown option: $1" >&2; usage 1 ;;
  esac
done

case "$by" in
  rg)       dim="ResourceGroupName" ;;
  service)  dim="ServiceName" ;;
  resource) dim="ResourceId" ;;
  type)     dim="ResourceType" ;;
  meter)    dim="MeterCategory" ;;
  none)     dim="" ;;
  *)        die "--by must be rg, service, resource, type, meter or none" ;;
esac

case "$period" in
  mtd)         timeframe="MonthToDate" ;;
  last-month)  timeframe="TheLastMonth" ;;
  week)        timeframe="WeekToDate" ;;
  billing-mtd) timeframe="BillingMonthToDate" ;;
  *)           die "--period must be mtd, last-month, week or billing-mtd" ;;
esac

date_re='^[0-9]{4}-[0-9]{2}-[0-9]{2}$'
if [[ -n "$from" || -n "$to" ]]; then
  [[ "$from" =~ $date_re && "$to" =~ $date_re ]] || die "--from and --to must both be given as YYYY-MM-DD"
fi

sub="$(az account show --query id -o tsv | tr -d '\r')"
scope="/subscriptions/$sub"
[[ -n "$scope_rg" ]] && scope="$scope/resourceGroups/$scope_rg"

aggregation='"aggregation": { "totalCost": { "name": "Cost", "function": "Sum" } }'

if $forecast; then
  # Whole calendar month: actual cost up to now plus forecast for the rest.
  month_start="$(date +%Y-%m-01)"
  month_end="$(date -d "$month_start +1 month -1 day" +%F)"
  endpoint="forecast"
  body='{
    "type": "ActualCost",
    "timeframe": "Custom",
    "timePeriod": { "from": "'"$month_start"'T00:00:00Z", "to": "'"$month_end"'T23:59:59Z" },
    "dataset": { "granularity": "Daily", '"$aggregation"' },
    "includeActualCost": true,
    "includeFreshPartialCost": false
  }'
  columns=(Cost UsageDate Currency CostStatus)
  daily=true
else
  endpoint="query"
  if [[ -n "$from" ]]; then
    time_json='"timeframe": "Custom", "timePeriod": { "from": "'"$from"'T00:00:00Z", "to": "'"$to"'T23:59:59Z" }'
  else
    time_json='"timeframe": "'"$timeframe"'"'
  fi
  granularity="None"
  $daily && granularity="Daily"
  grouping=""
  [[ -n "$dim" ]] && grouping=', "grouping": [ { "type": "Dimension", "name": "'"$dim"'" } ]'
  body='{
    "type": "ActualCost",
    '"$time_json"',
    "dataset": { "granularity": "'"$granularity"'", '"$aggregation$grouping"' }
  }'
  # The API returns columns in this order: aggregation, date, grouping, currency.
  columns=(Cost)
  $daily && columns+=(UsageDate)
  [[ -n "$dim" ]] && columns+=("$dim")
  columns+=(Currency)
fi

header="$(IFS=$'\t'; echo "${columns[*]}")"

# Daily: oldest day first, then highest cost. Otherwise: highest cost first.
if $daily; then sort_keys=(-k2,2n -k1,1gr); else sort_keys=(-k1,1gr); fi

if command -v column >/dev/null 2>&1; then
  align() { column -t -s $'\t'; }
else
  align() { cat; }
fi

url="https://management.azure.com$scope/providers/Microsoft.CostManagement/$endpoint?api-version=2023-11-01"
err_file="$(mktemp)"
trap 'rm -f "$err_file"' EXIT

# Fetch first, so that an API error stops the script instead of reaching the table.
attempts=3
for ((attempt = 1; ; attempt++)); do
  if rows="$(az rest --method post --url "$url" --body "$body" \
      --query "properties.rows" -o tsv 2>"$err_file")"; then
    break
  fi
  if grep -q "Too Many Requests" "$err_file" && ((attempt < attempts)); then
    echo "costs.sh: rate limited, retrying in 15s ($attempt/$((attempts - 1)))..." >&2
    sleep 15
    continue
  fi
  cat "$err_file" >&2
  exit 1
done

printf '%s' "$rows" \
  | tr -d '\r' \
  | sort -t $'\t' "${sort_keys[@]}" \
  | awk -F'\t' -v OFS='\t' -v hdr="$header" '
      BEGIN {
        print hdr
        n = split(hdr, h, "\t")
        for (i = 1; i <= n; i++) if (h[i] == "Currency") cur_col = i
      }
      NF { total += $1; cur = $cur_col; $1 = sprintf("%.2f", $1); print; rows++ }
      END {
        if (rows == 0) { print "(no cost data for this period)"; exit }
        # A single row is already the total.
        if (rows > 1) {
          line = sprintf("%.2f", total)
          for (i = 2; i <= n; i++)
            line = line OFS (i == cur_col ? cur : (i == 2 ? "TOTAL" : ""))
          print line
        }
      }' \
  | align
