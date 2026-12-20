#!/bin/bash
set -eu
parent=$1
live=$2
staged=$3
old="$staged.previous"
for i in {1..120}; do
  if ! kill -0 "$parent" 2>/dev/null; then
    mv "$live" "$old"
    if ! mv "$staged" "$live"; then mv "$old" "$live"; exit 1; fi
    if [[ ${4:-} == --test ]]; then "$live/Contents/MacOS/Luxi" --luxi-smoke
    elif ! open "$live"; then mv "$live" "$staged"; mv "$old" "$live"; open "$live"; exit 1; fi
    exit 0
  fi
  sleep .5
done
exit 1
