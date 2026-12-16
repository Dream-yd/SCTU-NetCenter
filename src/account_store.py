"""Local account profiles; passwords are protected by the current Windows user."""
import base64
import json
import os
import tempfile
import time
from pathlib import Path
import win32crypt


class JsonStore:
    def __init__(self, path):
        self.path = Path(path)

    def _read(self):
        if not self.path.exists():
            return {}
        data = json.loads(self.path.read_text(encoding='utf-8-sig'))
        if not isinstance(data, dict):
            raise ValueError('本地账号文件格式不正确')
        return data

    def _write(self, data):
        self.path.parent.mkdir(parents=True, exist_ok=True)
        fd, temporary = tempfile.mkstemp(dir=self.path.parent, prefix='.accounts-', suffix='.tmp')
        try:
            with os.fdopen(fd, 'w', encoding='utf-8') as stream:
                json.dump(data, stream, ensure_ascii=False, indent=2)
                stream.flush()
                os.fsync(stream.fileno())
            # AppData may be redirected by Windows package virtualization.
            # Resolve both paths before the atomic rename to keep them on one volume.
            destination = os.path.join(os.path.realpath(self.path.parent), self.path.name)
            source = os.path.realpath(temporary)
            # A Windows reader can briefly deny delete-sharing. Keep the original
            # intact and retry only the atomic replacement, never the edit itself.
            for delay in (0.025, 0.05, 0.1, 0.2, 0.4, None):
                try:
                    os.replace(source, destination)
                    break
                except PermissionError as error:
                    if delay is None or getattr(error, 'winerror', None) not in (5, 32, 33):
                        raise
                    time.sleep(delay)
        finally:
            if os.path.exists(temporary):
                os.unlink(temporary)


class AccountStore(JsonStore):
    def save(self, name, username, password):
        if not all(isinstance(value, str) for value in (name, username, password)):
            raise ValueError('账号名称、账号和密码必须是文本')
        name, username = name.strip(), username.strip()
        if not name or not username or not password:
            raise ValueError('请填写账号名称、校园网账号和密码')
        data = self._read()
        encrypted = win32crypt.CryptProtectData(password.encode('utf-8'), None, None, None, None, 0)
        data[name] = {'username': username, 'password': base64.b64encode(encrypted).decode('ascii')}
        self._write(data)

    def list(self):
        return [{'name': name, 'username': item['username']} for name, item in self._read().items()]

    def get(self, name):
        item = self._read()[name]
        encrypted = base64.b64decode(item['password'], validate=True)
        password = win32crypt.CryptUnprotectData(encrypted, None, None, None, 0)[1].decode('utf-8')
        return {'username': item['username'], 'password': password}

    def delete(self, name):
        data = self._read()
        del data[name]
        self._write(data)


class DefaultStore(JsonStore):
    def selected(self, accounts):
        name = self._read().get("name")
        return name if any(item["name"] == name for item in accounts) else None

    def select(self, name):
        self._write({"name": name})
