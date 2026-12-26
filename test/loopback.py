"""Local fixture only. Run from project root with paramiko installed."""
import sys,socket,os,threading,subprocess,pathlib,shutil
sys.path.insert(0,'test/sshlib')
import paramiko
class Local(paramiko.ServerInterface):
    def check_auth_password(self,u,p):
        return paramiko.AUTH_SUCCESSFUL if (u,p)==('fixture','local-test-only') else paramiko.AUTH_FAILED
    def get_allowed_auths(self,u):return "password"
    def check_channel_request(self,what,i):return paramiko.OPEN_SUCCEEDED if what=='session' else paramiko.OPEN_FAILED_ADMINISTRATIVELY_PROHIBITED
    def check_channel_exec_request(self,channel,cmd):return cmd==b"sh -c 'echo GPUDESK_READY; exec sh -s'"
hostkey=paramiko.RSAKey.generate(2048)
sock=socket.socket()
sock.bind(('127.0.0.1',0));sock.listen(1)
port=sock.getsockname()[1]
hosts=pathlib.Path('test/fixture_hosts')
hosts.write_text('')
def serve():
    con,_=sock.accept()
    ssh=paramiko.Transport(con);ssh.add_server_key(hostkey)
    try: ssh.start_server(server=Local())
    except (EOFError,ConnectionResetError,paramiko.SSHException):return
    ch=ssh.accept(12)
    if ch is None:return
    ch.sendall(b'GPUDESK_READY\n')
    # Only execute the local project probe, never run any input from the socket.
    probe=pathlib.Path('src/probe.sh').read_bytes().replace(b'\r',b'')+b'\n'
    r=ch.makefile('rb')
    assert r.read(len(probe))==probe
    bindir=pathlib.Path(shutil.which('git')).parent.parent/'usr'/'bin'
    shell=bindir/'sh.exe'
    mocks=b'''n=49
nvidia-smi() {
    case "$1" in
        --query-gpu=*) n=$((n+1)); echo "0, GPU-A, NVIDIA RTX 4090, 99, 12200, 24000, 73, 210"; echo "1, GPU-B, NVIDIA RTX 4090, 0, 6, 24000, $n, 32";;
        --query-compute-apps=*) echo 'GPU-A, 456, 12000';;
    esac
}
ps() { echo '    456 alice         0.0   1234 python3'; }
df() { echo '/dev/vda 1048576 524288 524288 50% /mnt/lab data'; }
timeout() { shift 3; "$@"; }
'''
    with subprocess.Popen([str(shell),'-s'],stdin=-1,stdout=-1,env=dict(os.environ,PATH=str(bindir))) as p:
        p.stdin.write(mocks+probe)
        for line in r:
            assert line.strip()==b'snapshot'
            p.stdin.write(b'snapshot\n');p.stdin.flush()
            for row in p.stdout:
                ch.sendall(row)
                if row.strip()==b'@@END':break
    ch.send_exit_status(0)
    ch.close()
    ssh.close()
def run():
    for _ in range(5):serve()
threading.Thread(target=run,daemon=True).start()
import ctypes,base64,json
class Blob(ctypes.Structure):
    _fields_=[('length',ctypes.c_uint32),('data',ctypes.c_char_p)]
target='fixture@127.0.0.1:'+str(port)
secret=b'local-test-only'
protected=Blob()
assert ctypes.windll.crypt32.CryptProtectData(ctypes.byref(Blob(len(secret),secret)),None,ctypes.byref(Blob(len(target),target.encode())),None,None,1,ctypes.byref(protected))
payload=json.dumps({target:base64.b64encode(ctypes.string_at(ctypes.c_void_p.from_buffer(protected,Blob.data.offset),protected.length)).decode()})
out=subprocess.run(['test/Check.exe','ssh',str(port),hostkey.get_base64()],env=dict(os.environ,GPUDESK_LOCAL_TEST='1'),input=payload.encode(),timeout=25)
sys.exit(out.returncode)
