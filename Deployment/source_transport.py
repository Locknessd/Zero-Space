"""GitHub CLI authentication helper; legacy history upload is explicitly disabled."""
from release_common import GIT


def git_auth(gh):
    return [GIT, "-c", "credential.helper=", "-c",
            'credential.https://github.com.helper=!"'+str(gh).replace('\\','/')+'" auth git-credential']


def push_history(gh, repository_url, branch):
    raise ValueError("SOURCE_MIGRATION_DISABLED_BY_OWNER: historical uploads are outside the deployment scope.")
