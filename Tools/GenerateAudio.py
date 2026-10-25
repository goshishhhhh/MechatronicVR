"""
Процедурная генерация звуков для «Паромщика» (синтез на numpy, без внешних сэмплов).

Запуск (Python из Blender, в нём есть numpy):
    "C:\\Program Files (x86)\\Steam\\steamapps\\common\\Blender\\5.2\\python\\bin\\python.exe" Tools\\GenerateAudio.py

Результат: WAV-файлы в Assets/Audio. Зацикленные звуки (вода, ветер, костёр, музыка) считаются
циклически, поэтому стыкуются без щелчка.
"""
import os
import wave

import numpy as np

SR = 32000
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "Audio")
RNG = np.random.default_rng(20261016)


def t_axis(seconds):
    return np.arange(int(seconds * SR)) / SR


def save(name, data, peak=0.9):
    """Сохраняет 16-бит WAV; моно (N) или стерео (N, 2). Нормализует по пику."""
    data = np.asarray(data, dtype=np.float64)
    m = np.max(np.abs(data))
    if m > 0:
        data = data / m * peak
    pcm = (np.clip(data, -1, 1) * 32767).astype("<i2")
    channels = 1 if pcm.ndim == 1 else pcm.shape[1]
    os.makedirs(OUT, exist_ok=True)
    path = os.path.join(OUT, name + ".wav")
    with wave.open(path, "wb") as w:
        w.setnchannels(channels)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())
    print(f"{name}: {pcm.shape[0] / SR:.1f} c, пик {np.max(np.abs(data)):.2f}, rms {np.sqrt(np.mean(data ** 2)):.3f}")


def noise(n):
    return RNG.standard_normal(n)


def band(sig, lo, hi, softness=0.35):
    """Полосовой фильтр через БПФ с плавными краями (циклический, подходит для петель)."""
    n = len(sig)
    spec = np.fft.rfft(sig)
    f = np.fft.rfftfreq(n, 1 / SR)
    lo_edge = np.clip((f - lo) / max(lo * softness, 1.0), 0, 1)
    hi_edge = np.clip((hi - f) / max(hi * softness, 1.0), 0, 1)
    spec *= (lo_edge * hi_edge)
    return np.fft.irfft(spec, n)


def lowpass(sig, hi):
    return band(sig, 0.0, hi)


def lfo(n, cycles, phase=0.0):
    """Периодическая огибающая 0..1 с целым числом периодов на отрезок — не ломает стык петли."""
    x = np.arange(n) / n
    return 0.5 + 0.5 * np.sin(2 * np.pi * (cycles * x + phase))


def expenv(n, tau, attack=0.004):
    t = np.arange(n) / SR
    env = np.exp(-t / tau)
    a = int(attack * SR)
    if a > 0:
        env[:a] *= np.linspace(0, 1, a)
    return env


def stereo(left, right):
    return np.stack([left, right], axis=1)


# --------------------------------------------------------------------------- амбиент

def water_ambience():
    seconds = 16
    n = int(seconds * SR)
    chans = []
    for side in range(2):
        rumble = lowpass(noise(n), 260) * 1.3
        lap = band(noise(n), 280, 1400)
        lap *= 0.25 + 0.75 * (lfo(n, 3, 0.1 * side) * 0.5 + lfo(n, 5, 0.37 + 0.2 * side) * 0.3 + lfo(n, 8, 0.7) * 0.2)
        shimmer = band(noise(n), 1800, 5200) * 0.07 * lfo(n, 7, 0.2 + 0.3 * side)
        chans.append(rumble * 0.9 + lap * 0.8 + shimmer)
    save("water_ambience", stereo(*chans), 0.8)


def wind_ambience():
    seconds = 18
    n = int(seconds * SR)
    chans = []
    for side in range(2):
        body = band(noise(n), 160, 950)
        gust = 0.15 + 0.85 * (lfo(n, 2, 0.15 * side) * 0.6 + lfo(n, 3, 0.55) * 0.4) ** 1.6
        whistle = band(noise(n), 560, 700, 0.15) * 0.22 * lfo(n, 4, 0.3 + 0.4 * side) ** 2
        chans.append(body * gust + whistle * gust)
    save("wind_ambience", stereo(*chans), 0.7)


def fire_crackle():
    seconds = 8
    n = int(seconds * SR)
    out = band(noise(n), 200, 900) * 0.02
    pops = int(seconds * 14)
    for _ in range(pops):
        start = RNG.integers(0, n)
        length = int(RNG.uniform(0.003, 0.016) * SR)
        burst = band(noise(length + 64), 1200, 7000)[:length] * np.exp(-np.arange(length) / (length * 0.3))
        amp = RNG.uniform(0.15, 1.0) ** 2
        idx = (start + np.arange(length)) % n          # циклическая запись
        out[idx] += burst * amp
    save("fire_crackle", out, 0.5)


# --------------------------------------------------------------------------- одиночные звуки

def splash(name, seed_offset, length=0.9, bright=1.0):
    n = int(length * SR)
    body = band(noise(n), 500, 4200 * bright) * expenv(n, 0.14, 0.006)
    out = body.copy()
    for _ in range(int(RNG.integers(4, 8))):
        start = int(RNG.uniform(0.02, 0.5) * SR)
        dur = int(RNG.uniform(0.05, 0.16) * SR)
        f0 = RNG.uniform(180, 520)
        tt = np.arange(dur) / SR
        chirp = np.sin(2 * np.pi * (f0 * tt + 0.5 * RNG.uniform(1500, 3500) * tt ** 2)) * np.exp(-tt / 0.03)
        out[start:start + dur] += chirp * RNG.uniform(0.08, 0.3)
    out += band(noise(n), 2500, 7000) * expenv(n, 0.05, 0.002) * 0.25
    save(name, out, 0.85)


def creak(name, length, f0, rate, bright):
    n = int(length * SR)
    t = np.arange(n) / SR
    glide = f0 * (1 + 0.25 * np.sin(2 * np.pi * 0.9 * t + RNG.uniform(0, 6)) + 0.2 * (t / length))
    phase = 2 * np.pi * np.cumsum(glide) / SR
    saw = 2 * ((phase / (2 * np.pi)) % 1) - 1
    stick = np.abs(np.sin(np.pi * rate * t + 0.3 * np.sin(2 * np.pi * 3.1 * t))) ** 0.7
    tone = band(saw, 220, 1900 * bright)
    hump = np.sin(np.pi * np.clip(t / length, 0, 1)) ** 1.5
    out = tone * stick * hump + band(noise(n), 700, 2600) * stick * hump * 0.18
    save(name, out, 0.6)


def hit_wood():
    n = int(0.9 * SR)
    t = np.arange(n) / SR
    drop = 45 + 60 * np.exp(-t / 0.08)
    thump = np.sin(2 * np.pi * np.cumsum(drop) / SR) * expenv(n, 0.22, 0.002)
    knock = (np.sin(2 * np.pi * 183 * t) * 0.6 + np.sin(2 * np.pi * 371 * t) * 0.35 + np.sin(2 * np.pi * 612 * t) * 0.2) * expenv(n, 0.14, 0.001)
    crack = lowpass(noise(n), 1400) * expenv(n, 0.07, 0.001)
    save("hit_wood", thump * 1.0 + knock * 0.5 + crack * 0.7, 0.95)


def dock_thump():
    n = int(0.8 * SR)
    t = np.arange(n) / SR
    drop = 40 + 35 * np.exp(-t / 0.1)
    thump = np.sin(2 * np.pi * np.cumsum(drop) / SR) * expenv(n, 0.3, 0.004)
    soft = lowpass(noise(n), 500) * expenv(n, 0.1, 0.003)
    save("dock_thump", thump + soft * 0.7, 0.9)


def spill():
    n = int(1.7 * SR)
    t = np.arange(n) / SR
    sweep = np.zeros(n)
    centre = 300 + 1700 * np.sin(np.pi * t / 1.7) ** 2
    for chunk in range(0, n, 2048):
        seg = noise(4096)
        f = centre[min(chunk, n - 1)]
        filtered = band(seg, f * 0.6, f * 1.6)[:2048]
        sweep[chunk:chunk + 2048] = filtered[: min(2048, n - chunk)]
    env = np.sin(np.pi * np.clip(t / 1.7, 0, 1)) ** 0.6
    out = sweep * env
    for _ in range(9):
        start = int(RNG.uniform(0.1, 1.4) * SR)
        dur = int(0.09 * SR)
        tt = np.arange(dur) / SR
        out[start:start + dur] += np.sin(2 * np.pi * (RNG.uniform(200, 480) * tt + 3000 * tt ** 2)) * np.exp(-tt / 0.03) * 0.4
    save("spill", out, 0.85)


def footstep(name, f0):
    n = int(0.24 * SR)
    t = np.arange(n) / SR
    body = np.sin(2 * np.pi * f0 * t) * expenv(n, 0.05, 0.001)
    wood = band(noise(n), 200, 1000) * expenv(n, 0.035, 0.001)
    click = band(noise(n), 1500, 5000) * expenv(n, 0.01, 0.0005) * 0.3
    save(name, body * 0.9 + wood * 0.9 + click, 0.8)


def bell(name, f0, length, level_partials=(1.0, 0.55, 0.45, 0.28, 0.14)):
    n = int(length * SR)
    t = np.arange(n) / SR
    ratios = (1.0, 2.0, 2.76, 5.4, 8.93)
    taus = (2.2, 1.3, 1.0, 0.45, 0.25)
    out = np.zeros(n)
    for r, tau, amp in zip(ratios, taus, level_partials):
        det = 1 + RNG.uniform(-0.0015, 0.0015)
        out += np.sin(2 * np.pi * f0 * r * det * t) * np.exp(-t / tau) * amp
    out *= np.minimum(1.0, t / 0.002)
    save(name, out, 0.75)


def chime_arrive():
    n = int(2.8 * SR)
    t = np.arange(n) / SR
    out = np.zeros(n)
    for start, f in ((0.0, 659.3), (0.28, 987.8)):
        s = int(start * SR)
        tt = t[: n - s]
        note = (np.sin(2 * np.pi * f * tt) + 0.35 * np.sin(2 * np.pi * f * 2 * tt) + 0.12 * np.sin(2 * np.pi * f * 3 * tt)) * np.exp(-tt / 0.9)
        note *= np.minimum(1.0, tt / 0.003)
        out[s:] += note
    save("chime_arrive", out, 0.7)


# --------------------------------------------------------------------------- музыка

def music_night():
    seconds = 48
    n = int(seconds * SR)
    t = np.arange(n) / SR

    def midi(m):
        return 440.0 * 2 ** ((m - 69) / 12)

    chords = [
        [45, 52, 57, 60, 64],   # Am: A2 E3 A3 C4 E4
        [41, 48, 53, 57, 60],   # F:  F2 C3 F3 A3 C4
        [48, 55, 60, 64, 67],   # C:  C3 G3 C4 E4 G4
        [43, 50, 55, 59, 62],   # G:  G2 D3 G3 B3 D4
    ]
    seg = n // len(chords)
    left = np.zeros(n)
    right = np.zeros(n)
    for ci, chord in enumerate(chords):
        centre = ci * seg + seg // 2
        # гладкое окно длиннее сегмента: аккорды перетекают друг в друга, по кругу
        idx = (np.arange(seg * 2) - seg + centre) % n
        w = np.sin(np.pi * np.arange(seg * 2) / (seg * 2)) ** 2
        for note in chord:
            f = midi(note)
            for out, det in ((left, 1.0012), (right, 0.9988)):
                tt = idx / SR
                voice = np.sin(2 * np.pi * f * det * tt) + 0.28 * np.sin(2 * np.pi * f * 2 * det * tt) + 0.08 * np.sin(2 * np.pi * f * 3 * det * tt)
                out[idx] += voice * w * (0.22 if note < 50 else 0.16)

    # редкие щипковые ноты минорной пентатоники с эхом
    scale = [69, 72, 74, 76, 79, 81, 84]
    plucks_l = np.zeros(n)
    plucks_r = np.zeros(n)
    cursor = 2.0
    while cursor < seconds - 3:
        note = int(RNG.choice(scale[:6]))
        f = midi(note)
        length = int(2.4 * SR)
        tt = np.arange(length) / SR
        tone = (np.sin(2 * np.pi * f * tt) + 0.3 * np.sin(2 * np.pi * f * 2 * tt) + 0.1 * np.sin(2 * np.pi * f * 3 * tt)) * np.exp(-tt / 0.75)
        tone *= np.minimum(1.0, tt / 0.004)
        start = int(cursor * SR)
        pan = RNG.uniform(0.25, 0.75)
        for delay, gain in ((0.0, 1.0), (0.46, 0.34), (0.92, 0.14)):
            s = (start + int(delay * SR) + np.arange(length)) % n
            plucks_l[s] += tone * gain * (1 - pan)
            plucks_r[s] += tone * gain * pan
        cursor += RNG.uniform(3.2, 6.0)

    L = left * 0.7 + plucks_l * 0.5
    R = right * 0.7 + plucks_r * 0.5
    L = lowpass(L, 3800)
    R = lowpass(R, 3800)
    save("music_night", stereo(L, R), 0.7)


def main():
    # Вода, ветер, плески, шаги, удары, колокола и сигнал прибытия заменены настоящими записями CC0
    # (см. Assets/Audio/CREDITS.md), их здесь больше не синтезируем, чтобы не затереть.
    # Остаётся синтез того, для чего подходящих CC0-записей пока нет.
    fire_crackle()
    creak("oar_creak_0", 0.75, 190, 38, 1.0)
    creak("oar_creak_1", 0.6, 240, 52, 0.9)
    creak("hull_creak_0", 1.3, 105, 20, 0.7)
    creak("hull_creak_1", 1.0, 135, 27, 0.75)
    music_night()


if __name__ == "__main__":
    main()
