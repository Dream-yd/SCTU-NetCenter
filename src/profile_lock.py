"""Cross-process lock for account/default snapshots and mutations."""
import contextlib
import errno
import msvcrt
import time


@contextlib.contextmanager
def profile_lock(directory, timeout=15):
    """Serialize profile/default read-modify-write operations across processes."""
    directory.mkdir(parents=True, exist_ok=True)
    # Windows can lock a byte range beyond EOF. Seeding byte zero before
    # acquiring it races with a process that already owns the same range.
    with (directory / '.profiles.lock').open('a+b', buffering=0) as stream:
        deadline = time.monotonic() + timeout
        while True:
            stream.seek(0)
            try:
                msvcrt.locking(stream.fileno(), msvcrt.LK_NBLCK, 1)
                break
            except OSError as exc:
                if exc.errno not in (errno.EACCES, errno.EAGAIN, errno.EDEADLK) and getattr(exc, 'winerror', None) not in (33, 36):
                    raise
                if time.monotonic() >= deadline:
                    raise TimeoutError('账号库正被使用，请稍后重试') from exc
                time.sleep(0.05)
        try:
            yield
        finally:
            stream.seek(0)
            msvcrt.locking(stream.fileno(), msvcrt.LK_UNLCK, 1)
