import os


def canonical_path(path):
    """生成 Windows 下大小写不敏感的路径键。"""
    return os.path.normcase(os.path.abspath(os.fspath(path)))


def display_path(path):
    return os.path.abspath(os.fspath(path))
