#!/bin/bash
# Runs Redis's own test suite (runtest) unit by unit against the exes of a local
# build. Started by scripts/test-suite.ps1, in the pinned MSYS2 environment.
#
# Usage: test-suite.sh <build tree> <test tools dir> <work dir> <known issues file> <workers> [<unit>...]
#
# Every unit runs in its own runtest, in <workers> parallel copies of the test
# folder: upstream's runtest stops the whole run at the first unit that breaks,
# which on MSYS2 hides most of the suite. Units that fail in a way the known
# issues file doesn't list run once more, alone, at the end.
# Leaves in <work dir>: results.txt, logs/<unit>.log. Exit code 1 if a unit has
# a failure that isn't known.
set -uo pipefail
export LC_ALL=C

tree=$(cygpath -ua "$1") tools=$(cygpath -ua "$2") work=$(cygpath -ua "$3") known=$(cygpath -ua "$4") workers=$5
shift 5
export PATH=$tools/bin:$PATH TCL_LIBRARY=$tools/usr/lib/tcl8.6

unit_idle_limit=600    # seconds without progress before runtest gives up
unit_hard_limit=2400   # seconds before a unit is stopped

# Deletes files and folders, trying again for up to 30 seconds: on Windows this
# fails while another program has one of them open or is still deleting them
# (a delete in Explorer, the search index, a virus scanner).
remove() {
  local try
  for ((try = 0; try < 15; try++)); do
    rm -rf -- "$@" 2> /dev/null && return
    (( try == 0 )) && echo "Waiting for another program to let go of the old files in $PWD"
    sleep 2
  done
  rm -rf -- "$@" && return
  echo "Could not delete the old files in $PWD. Close Explorer windows, terminals and programs that use this folder, then try again." >&2
  return 1
}

cd "$work" || exit 2
remove logs claims status w[0-9]* results.txt || exit 2
mkdir -p logs claims status

# Known issues: "<kind> <unit or *> <text>", see the file itself.
mapfile -t known_lines < <(tr -d '\r' < "$known" | grep -vE '^[[:space:]]*(#|$)')
skip_args=()
for line in "${known_lines[@]}"; do
  read -r kind _ text <<< "$line"
  [[ $kind == skiptest ]] && skip_args+=(--skiptest "$text")
done

skip_reason() { # unit
  local line kind unit text
  for line in "${known_lines[@]}"; do
    read -r kind unit text <<< "$line"
    # $unit unquoted on purpose: a pattern, so * matches every unit.
    [[ $kind == skip && $1 == $unit ]] && { echo "$text"; return; }
  done
  grep -qE 'tests/modules/|\$testmodule' "$tree/tests/$1.tcl" && echo "needs Redis's test modules, which this build doesn't make"
}

is_known() { # unit, failure line
  local line kind unit text
  for line in "${known_lines[@]}"; do
    read -r kind unit text <<< "$line"
    [[ $kind == fail && $1 == $unit && $2 == *"$text"* ]] && return 0
  done
  return 1
}

# Copy of the test folder with the built exes, so units don't share tests/tmp.
make_copy() {
  mkdir -p "$1/src"
  cp "$tree"/src/redis-*.exe "$1/src/"
  cp -r "$tree/tests" "$tree/utils" "$tree/runtest" "$tree/redis.conf" "$tree/sentinel.conf" "$1/"
  mkdir -p "$1/tests/tmp"
}

# Runs one unit; writes status/<name> as "<result>|<seconds>|<passed>|<unit>"
# and the failures to status/<name>.failures.
run_unit() { # unit, copy, base port
  local unit=$1 copy=$2 port=$3 name=${1//\//_} start=$SECONDS rc passed result line
  local log=$work/logs/$name.log
  (cd "$copy" && exec timeout -k 10 $unit_hard_limit ./runtest --single "$unit" --clients 1 \
    --baseport "$port" --portcount 400 --timeout $unit_idle_limit --tags -modules "${skip_args[@]}") \
    < /dev/null 2>&1 | sed -u 's/\x1b\[[0-9;]*m//g' > "$log"
  rc=${PIPESTATUS[0]}
  passed=$(grep -c '^\[ok\]' "$log")
  grep -E '^\[(err|exception|TIMEOUT)\]' "$log" | sed "s/ in tests\/[^ ]*\.tcl\$//" | sort -u > "status/$name.failures"
  # Stopped without saying why: no "All tests passed" and no failure either.
  if [[ ! -s status/$name.failures ]] && ! grep -q 'All tests passed' "$log"; then
    if (( rc == 124 || rc == 137 )); then echo "stopped after $unit_hard_limit seconds"
    else echo "ended early (exit code $rc): $(grep -v '^$' "$log" | tail -1 | cut -c1-200)"; fi > "status/$name.failures"
  fi
  result=PASS
  if [[ -s status/$name.failures ]]; then
    result=KNOWN
    while IFS= read -r line; do is_known "$unit" "$line" || result=FAIL; done < "status/$name.failures"
  fi
  echo "$result|$((SECONDS - start))|$passed|$unit" > "status/$name"
}

report() { # unit, prefix
  local result secs passed unit
  IFS='|' read -r result secs passed unit < "status/${1//\//_}"
  printf '%s %-5s %s (%s s, %s tests passed)\n' "$2" "$result" "$unit" "$secs" "$passed"
  [[ $result == FAIL ]] && sed 's/^/           /' "status/${1//\//_}.failures" | cut -c1-220 | head -10
  return 0
}

all_units=()
while IFS= read -r unit; do all_units+=("$unit"); done < <(cd "$tree" && ./runtest --list-tests | tr -d '\r' | grep '/')
(( ${#all_units[@]} > 0 )) || { echo 'runtest --list-tests gave no units' >&2; exit 2; }
(( $# > 0 )) && all_units=("$@")

units=() skipped=()
for unit in "${all_units[@]}"; do
  [[ -f $tree/tests/$unit.tcl ]] || { echo "No such unit: $unit" >&2; exit 2; }
  reason=$(skip_reason "$unit")
  if [[ -n $reason ]]; then skipped+=("$unit: $reason"); else units+=("$unit"); fi
done
total=${#units[@]}
# Cluster units start up to 20 servers each, all connected to each other. With
# more than a few at once Windows runs out of socket buffers (WSAENOBUFS) and
# unrelated units fail too, so only the first workers take them. The long
# integration units go first, or they would hold up the end of the run.
cluster=() integration=() other=()
for unit in "${units[@]}"; do
  case $unit in
    unit/cluster/*) cluster+=("$unit") ;;
    integration/*) integration+=("$unit") ;;
    *) other+=("$unit") ;;
  esac
done
units=("${cluster[@]}" "${integration[@]}" "${other[@]}")
cluster_workers=3
(( total > 0 )) || { echo 'Every unit asked for is on the skip list:'; printf '  %s\n' "${skipped[@]}"; exit 2; }
(( workers > total )) && workers=$total
echo "$total units to run, ${#skipped[@]} left out, $workers at a time"

started=$SECONDS
worker() { # number
  local copy=$work/w$1 base=$((21000 + $1 * 1000)) i n=0
  make_copy "$copy"
  for i in "${!units[@]}"; do
    (( i < ${#cluster[@]} && $1 >= cluster_workers )) && continue
    mkdir "claims/$i" 2> /dev/null || continue   # another worker has it
    # Two port ranges in turn: a range can stay busy for a while after a unit.
    run_unit "${units[i]}" "$copy" $((base + (n++ % 2) * 450))
    report "${units[i]}" "$(printf '[%3d/%d]' "$(ls -d status/*.failures | wc -l)" "$total")"
  done
}
for ((k = 0; k < workers; k++)); do worker "$k" & done
wait
# A unit whose worker stopped early (e.g. its copy couldn't be made) has no
# result: count it as a failure, so it runs again below instead of vanishing.
for unit in "${units[@]}"; do
  name=${unit//\//_}
  [[ -f status/$name ]] && continue
  echo "did not run: its worker stopped early" > "status/$name.failures"
  echo "FAIL|0|0|$unit" > "status/$name"
done

# Second chance, one at a time: some tests depend on timing and fail when the
# PC is busy.
retry=()
for unit in "${units[@]}"; do [[ $(< "status/${unit//\//_}") == FAIL* ]] && retry+=("$unit"); done
if (( ${#retry[@]} > 0 )); then
  echo
  echo "Running ${#retry[@]} failed unit(s) again, one at a time"
  make_copy "$work/w90"
  n=0
  for unit in "${retry[@]}"; do
    name=${unit//\//_}
    [[ -f logs/$name.log ]] && mv "logs/$name.log" "logs/$name.first-run.log"
    run_unit "$unit" "$work/w90" $((30000 + (n++ % 2) * 450))
    report "$unit" '[again]  '
    sed -i 's/^PASS|/FLAKY|/' "status/$name"
  done
fi

count() { local u n=0; for u in "${units[@]}"; do [[ $(< "status/${u//\//_}") == "$1|"* ]] && n=$((n + 1)); done; echo $n; }
tests=0
for unit in "${units[@]}"; do IFS='|' read -r _ _ passed _ < "status/${unit//\//_}"; tests=$((tests + passed)); done
list() { # result, title
  local u name
  (( $(count "$1") > 0 )) || return 0
  echo
  echo "$2"
  for u in "${units[@]}"; do
    name=${u//\//_}
    [[ $(< "status/$name") == "$1|"* ]] || continue
    echo "  $u"
    sed 's/^/      /' "status/$name.failures" | cut -c1-300
  done
}
{
  echo "Units: $(count PASS) passed, $(count FLAKY) passed on the second try, $(count KNOWN) with known MSYS2 failures only, $(count FAIL) with new failures, ${#skipped[@]} left out"
  echo "Single tests passed: $tests"
  echo "Time: $(( (SECONDS - started) / 60 )) minutes"
  list FAIL 'NEW FAILURES (not on the list of known MSYS2 issues):'
  list FLAKY 'Passed on the second try (depends on timing):'
  list KNOWN 'Known MSYS2 failures:'
  if (( ${#skipped[@]} > 0 )); then echo; echo 'Left out:'
    printf '  %s\n' "${skipped[@]}" | grep -v "test modules"
    n=$(printf '%s\n' "${skipped[@]}" | grep -c "test modules")
    (( n > 0 )) && echo "  $n units that need Redis's test modules, which this build doesn't make"
  fi
} > results.txt
fails=$(count FAIL)
# The copies are large and only useful for looking into a failure.
(( fails == 0 )) && rm -rf w[0-9]*
rm -rf claims
(( fails == 0 ))
