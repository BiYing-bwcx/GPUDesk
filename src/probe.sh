export LC_ALL=C
limited() {
  if command -v timeout >/dev/null 2>&1; then
    timeout -k 1 6 "$@" </dev/null 2>/dev/null
  else
    "$@" </dev/null 2>/dev/null
  fi
}
snapshot() {
  gpu_jobs=
  printf '%s\n' '@@BEGIN' '@@GPU'
  if command -v nvidia-smi >/dev/null 2>&1; then
    limited nvidia-smi --query-gpu=index,uuid,name,utilization.gpu,memory.used,memory.total,temperature.gpu,power.draw --format=csv,noheader,nounits || echo '@@GPU_ERR'
    echo '@@APP'
    gpu_jobs=$(limited nvidia-smi --query-compute-apps=gpu_uuid,pid,used_memory --format=csv,noheader,nounits || echo '@@APP_ERR')
    printf '%s\n' "$gpu_jobs"
  else
    echo '@@NO_GPU'
  fi
  echo '@@PS'
  procs=$(limited ps -e -ww -o pid=,user:64=,pcpu=,rss=,comm= | awk 'NF>=5 {$1=$1;print}')
  printf '%s\n' "$procs"
  echo '@@CWD'
  # Join by this host's PID. Keep boot attribution on the system tab, but
  # only inspect user/root working directories for actual GPU jobs.
  { printf '%s\n' "$gpu_jobs" | awk -F, 'NF==3 {gsub(/[[:space:]]/,"",$2); if ($2~/^[0-9]+$/) print "GPU", $2}'; printf '%s\n' "$procs"; } |
  awk '$1=="GPU" {gpu[$2]=1;next}
       $1~/^[0-9]+$/ {u=tolower($2); if (u=="boot" || (($1 in gpu) && (u=="user" || u=="root"))) print $1, (($1 in gpu) ? 1 : 0)}' |
  if command -v python3 >/dev/null 2>&1; then
    python3 -I -S -c '
import os,re,sys
def unescape(field):
    return re.sub(r"\\([0-7]{3})",lambda m:chr(int(m.group(1),8)),field)
def under(path,base):
    return path==base or path.startswith(base.rstrip("/")+"/")
def mounts(pid):
    try:
        with open("/proc/"+pid+"/mountinfo",encoding="utf-8",errors="surrogateescape") as table:
            for row in table:
                f=row.split()
                if len(f)>5:
                    yield f[2],unescape(f[3]),unescape(f[4])
    except OSError:
        return
disk=re.compile(r"^(/data[0-9]*)/([^/]+)",re.I)
data_volumes=[m for m in mounts("self") if re.match(r"^/data[0-9]*(?:/|$)",m[2],re.I)]
def data_path(pid,cwd):
    # Resolve the working directory through its own mount namespace, not
    # another process, the interpreter, or paths found in training arguments.
    if not data_volumes: return None
    visible=[m for m in mounts(pid) if under(cwd,m[2])]
    if not visible: return None
    device,root,point=max(visible,key=lambda m:len(m[2]))
    source=root.rstrip("/")+cwd[len(point.rstrip("/")):]
    source=source or "/"
    matches=set()
    for dev,base,host in data_volumes:
        if dev!=device or not under(source,base): continue
        full=host+source[len(base.rstrip("/")):]
        name=disk.match(full)
        if not name or name.group(2) in (".",".."): continue
        matches.add(name.group(0))
    if len(matches)==1: return matches.pop()
    if len(matches)>1: return "!ambiguous"
    return None
for row in sys.stdin:
    pid,gpu=row.split()
    link="/proc/"+pid+"/cwd"
    try: path=os.readlink(link)
    except PermissionError:
        print(pid+" !denied")
        continue
    except OSError: continue
    if not path.startswith("/") or path.endswith(" (deleted)"): continue
    direct=disk.match(path)
    mapped=data_path(pid,path) if gpu=="1" else None
    if mapped:
        try:
            if os.readlink(link)!=path: continue
        except OSError: continue
        if mapped.startswith("/") and (not direct or mapped!=direct.group(0)):
            mapped="@"+mapped
        path=mapped
    elif direct:
        path=direct.group(0)
    if not any(c in path for c in "\n\r\t"):
        sys.stdout.buffer.write(os.fsencode(pid+" "+path+"\n"))
' 2>/dev/null
  else
    while read -r pid gpu; do
      dir=$(readlink "/proc/$pid/cwd" 2>/dev/null) || continue
      case "$dir" in *[[:cntrl:]]*) continue;; esac
      printf '%s %s\n' "$pid" "$dir"
    done
  fi
  unset procs gpu_jobs
  echo '@@DISK'
  # Some hosts return a non-zero status when one stale or inaccessible
  # mountpoint is encountered, even though df has already emitted usable rows.
  # Keep those valid rows and report an error only when nothing was returned.
  disk_rows=$(limited df -P -k -x tmpfs -x devtmpfs -x squashfs -x efivarfs -x nsfs -x ramfs -x proc -x sysfs || true)
  if [ -n "$disk_rows" ]; then
    printf '%s\n' "$disk_rows"
  else
    echo '@@DISK_ERR'
  fi
  echo '@@END'
}
