#!/bin/bash
# probe-security.sh: provera zaštite na uređaju. SAMO ČITA, ništa ne menja.
#   sudo bash probe-security.sh
# OK = u redu, FAIL = treba pogledati, INFO = stanje koje zavisi od uređaja ili izbora.
export LC_ALL=C PATH=/usr/sbin:/usr/bin:/sbin:/bin
[ "$(id -u)" = 0 ] || { echo "pokreni sa sudo"; exit 2; }

fail=0
ok() { echo "OK    $1"; }
bad() { echo "FAIL  $1"; fail=$((fail + 1)); }
info() { echo "INFO  $1"; }
check() { local what=$1; shift; if "$@" > /dev/null 2>&1; then ok "$what"; else bad "$what"; fi; }
has() { grep -q -- "$1" <<< "$2"; }

echo "== paketi"
for p in cloudandbear-desktop cloudandbear-security auditd lynis debsums; do
  v=$(dpkg-query -W -f='${Status} ${Version}' "$p" 2> /dev/null)
  if has 'install ok installed' "$v"; then ok "$p ${v##* }"; else bad "$p nije instaliran"; fi
done

echo "== servisi"
for u in cloudandbear-firewall apparmor auditd; do check "$u radi" systemctl is-active --quiet "$u"; done
check "dnevni časovnik zakrpa" systemctl is-enabled --quiet apt-daily-upgrade.timer

echo "== zaštitni zid"
rules=$(nft list table inet cloudandbear 2> /dev/null)
has 'policy drop' "$rules"; r=$?; [ $r = 0 ] && ok "dolazno se odbija" || bad "nema pravila (dolazno je otvoreno)"
has 'chain published' "$rules" && ok "objavljeni portovi kontejnera se filtriraju" || bad "nema lanca published"
home=$(nft list set inet cloudandbear home_ifaces 2> /dev/null | sed -n 's/.*elements = { \(.*\) }.*/\1/p')
info "kućni adapteri: ${home:-nijedan (SSH sa mreže ne prolazi)}"

echo "== SSH"
if systemctl is-active --quiet ssh; then
  conf=$(sshd -T 2> /dev/null)
  has '^passwordauthentication no$' "$conf" && ok "prijava samo ključem" || bad "prijava lozinkom je uključena"
  has '^permitrootlogin no$' "$conf" && ok "root se ne prijavljuje" || bad "root sme da se prijavi"
else
  info "SSH server ne radi"
fi

echo "== nadzor"
check "dnevnik ostaje posle restarta" sh -c 'ls /var/log/journal/*/*.journal'
audit=$(auditctl -l 2> /dev/null)
has 'sudo' "$audit" && has '/etc/passwd' "$audit" && ok "auditd beleži sudo i naloge" || bad "auditd pravila nisu učitana"
profiles=$(cat /sys/kernel/security/apparmor/profiles 2> /dev/null)
n=$(grep -c '^cloudandbear-.*(complain)' <<< "$profiles")
[ "$n" = 3 ] && ok "tri probna AppArmor profila (samo beleže)" || bad "probnih AppArmor profila: $n od 3"

echo "== jezgro"
for s in kernel.kptr_restrict kernel.dmesg_restrict kernel.yama.ptrace_scope kernel.unprivileged_bpf_disabled; do
  v=$(sysctl -n "$s" 2> /dev/null)
  [ "${v:-0}" -ge 1 ] && ok "$s = $v" || bad "$s = ${v:-?}"
done

echo "== izvori paketa"
sources=$(cat /etc/apt/sources.list /etc/apt/sources.list.d/*.list /etc/apt/sources.list.d/*.sources 2> /dev/null | grep -v '^[[:space:]]*#')
has 'CloudAndBear-Desktop' "$sources" && ok "naš repozitorijum je u izvorima" || bad "naš repozitorijum nije u izvorima"
has 'trusted=yes' "$sources" && bad "neki izvor ima trusted=yes (bez provere potpisa)" || ok "nijedan izvor bez provere potpisa"
has '^deb.*cdrom:' "$sources" && bad "ostao je cdrom izvor" || ok "nema cdrom izvora"
check "javni ključ iz paketa" test -f /usr/share/keyrings/cloudandbear.asc

echo "== nalozi i popravka"
id -nG cloudandbear 2> /dev/null | tr ' ' '\n' | grep -qx docker && bad "sistemski nalog cloudandbear je u grupi docker" || ok "sistemski nalog nije u grupi docker"
info "u grupi docker: $(getent group docker | cut -d: -f4)"
check "skripta i polkit akcija za dugme Popravi" test -x /usr/lib/cloudandbear/security-fix -a -f /usr/share/polkit-1/actions/org.cloudandbear.security.policy

echo "== zavisi od uređaja"
sb=$(mokutil --sb-state 2> /dev/null | head -1)
info "${sb:-Secure Boot: nepoznato}"
info "potpisan GRUB: $(dpkg-query -W -f='${Status}' grub-efi-amd64-signed 2> /dev/null | grep -q 'install ok installed' && echo instaliran || echo 'NIJE instaliran (Secure Boot ne uključivati)')"
lsblk -s -n -o TYPE "$(findmnt -no SOURCE / | cut -d'[' -f1)" 2> /dev/null | grep -q crypt && info "disk je šifrovan" || info "disk nije šifrovan (samo ponovnom instalacijom)"

echo
[ "$fail" = 0 ] && echo "SVE U REDU" || echo "FAIL: $fail"
exit 0
