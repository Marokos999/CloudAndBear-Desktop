#!/bin/sh
# Prelazak sa nouveau na vlasnički NVIDIA drajver (Debian 13, serija 550) i povratak. Pokreće se kao root:
#   sudo sh cloudandbear-nvidia.sh install   - instalira drajver; posle toga restart i upis ključa (Secure Boot)
#   sudo sh cloudandbear-nvidia.sh status    - šta je učitano i da li je ključ upisan
#   sudo sh cloudandbear-nvidia.sh remove    - vraća nouveau
# Bez X servera: samo modul jezgra, EGL/GLES i GBM (desktop crta preko DRM/KMS-a i GBM-a).
set -eu

SOURCES=/etc/apt/sources.list.d/debian.sources
MODPROBE=/etc/modprobe.d/cloudandbear-nvidia.conf
MOK=/var/lib/dkms/mok.pub
PACKAGES="linux-headers-amd64 nvidia-kernel-dkms nvidia-driver-libs libgles-nvidia2 libnvidia-allocator1 libnvidia-egl-gbm1"

[ "$(id -u)" = 0 ] || { echo "Pokreni sa sudo."; exit 1; }

secure_boot() { mokutil --sb-state 2>/dev/null | grep -q "SecureBoot enabled"; }

status() {
    echo "Drajver u upotrebi: $(lspci -k 2>/dev/null | grep -A3 VGA | sed -n 's/.*Kernel driver in use: //p')"
    echo "Paket: $(dpkg-query -W -f '${Version} ${db:Status-Status}' nvidia-kernel-dkms 2>/dev/null || echo 'nije instaliran')"
    command -v dkms >/dev/null && dkms status 2>/dev/null | sed 's/^/dkms: /'
    if secure_boot; then
        echo "Secure Boot: uključen"
        [ -f "$MOK" ] && mokutil --test-key "$MOK" 2>&1 | sed 's/^/ključ: /'
    else
        echo "Secure Boot: isključen"
    fi
    for p in modeset fbdev; do
        [ -r /sys/module/nvidia_drm/parameters/$p ] && echo "nvidia-drm $p: $(cat /sys/module/nvidia_drm/parameters/$p)"
    done
    ls /usr/lib/x86_64-linux-gnu/gbm/ 2>/dev/null | sed 's/^/gbm: /'
    return 0
}

install() {
    if ! grep -q "non-free\( \|$\)" "$SOURCES"; then
        cp "$SOURCES" "$SOURCES.pre-nvidia"
        sed -i 's/^Components: main contrib non-free-firmware$/Components: main contrib non-free non-free-firmware/' "$SOURCES"
        mv "$SOURCES.pre-nvidia" /var/backups/debian.sources.pre-nvidia
    fi
    apt-get update
    # bez preporučenih paketa: oni dovlače X server i alate koji ovde ne trebaju
    apt-get install -y --no-install-recommends $PACKAGES

    cat > "$MODPROBE" <<CONF
# CloudAndBear: vlasnički NVIDIA drajver umesto nouveau; modeset i fbdev trebaju za DRM/KMS bez X servera
blacklist nouveau
options nouveau modeset=0
options nvidia-drm modeset=1 fbdev=1
CONF
    update-initramfs -u

    if secure_boot; then
        [ -f "$MOK" ] || dkms generate_mok
        if mokutil --test-key "$MOK" 2>&1 | grep -q "already enrolled"; then
            echo "Ključ je već upisan."
        else
            echo
            echo "Secure Boot je uključen: ključ kojim su moduli potpisani mora da se upiše."
            echo "Sada smisli jednokratnu lozinku (traži se još jednom pri sledećem pokretanju)."
            mokutil --import "$MOK"
            echo
            echo "Pri restartu se pojavljuje plavi ekran 'MOK management':"
            echo "  Enroll MOK -> Continue -> Yes -> ta lozinka -> Reboot"
            echo "Ako ga preskočiš, drajver se ne učitava i ostaje samo konzola (SSH radi)."
        fi
    fi
    echo
    echo "Gotovo. Restartuj računar: sudo reboot"
}

remove() {
    rm -f "$MODPROBE"
    apt-get purge -y --auto-remove '*nvidia*' || true
    # firmver koji treba nouveau-u nosi "nvidia" u imenu, pa ga je brisanje odnelo
    apt-get install -y firmware-nvidia-graphics firmware-misc-nonfree
    update-initramfs -u
    echo "Vraćen je nouveau. Restartuj računar: sudo reboot"
}

case "${1:-}" in
    install) install ;;
    status) status ;;
    remove) remove ;;
    *) echo "Upotreba: $0 install|status|remove"; exit 1 ;;
esac
