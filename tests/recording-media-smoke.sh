#!/usr/bin/env bash
set -euo pipefail
work=$(mktemp -d)
trap 'rm -rf -- "$work"' EXIT
umask 077
ffmpeg -nostdin -v error -f lavfi -i testsrc2=size=960x540:rate=12 \
  -f lavfi -i sine=frequency=440:sample_rate=48000 -t 1.2 \
  -c:v libvpx -deadline realtime -cpu-used 8 -c:a libopus -f webm -live 1 "$work/synthetic.webm"
for count in headers frames; do
  args=(-v warning -fflags +noparse+nofillin -max_alloc 67108864 -threads 1 -protocol_whitelist file \
    -format_whitelist matroska,webm -max_streams 2 -probesize 2097152 -analyzeduration 5000000)
  if [[ $count == frames ]]; then args+=(-count_frames); fi
  if ! ffprobe "${args[@]}" -show_entries stream=codec_type,codec_name,width,height,sample_rate,channels,nb_read_frames \
      -of json "$work/synthetic.webm" > "$work/probe.json" 2> "$work/stderr"; then
    cat "$work/stderr" >&2
    exit 1
  fi
  if [[ -s $work/stderr ]]; then cat "$work/stderr" >&2; exit 1; fi
  cat "$work/probe.json"
done
ffmpeg -nostdin -v warning -xerror -err_detect explode -fflags +noparse+nofillin -max_alloc 67108864 \
  -threads 1 -protocol_whitelist file -format_whitelist matroska,webm -max_streams 2 -i "$work/synthetic.webm" \
  -map 0:v:0 -map 0:a:0 -threads 1 -nostats -stats_period 60 -progress pipe:1 -f null - \
  > "$work/progress" 2> "$work/stderr"
if [[ -s $work/stderr ]]; then cat "$work/stderr" >&2; exit 1; fi
cat "$work/progress"
