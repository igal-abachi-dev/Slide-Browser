#define _CRT_SECURE_NO_WARNINGS
#include <windows.h>

/* End a page process by id. The engine's runtime has no kill that its server code may call. */
int slide_kill(unsigned int pid)
{
    HANDLE process = OpenProcess(PROCESS_TERMINATE, FALSE, pid);
    if (!process)
        return -1;
    int done = TerminateProcess(process, 9) ? 0 : -1;
    CloseHandle(process);
    return done;
}

/*
 * A page process that can read and change nothing of the user's. It runs under a token that must pass
 * every access check twice, once as the user and once as the groups below, so the user's own files are
 * out of reach while Windows' libraries stay readable. It is at low integrity, may start no program,
 * may make no new executable code, and inherits only the NUL device.
 */
#include <aclapi.h>
#include <sddl.h>
#include <stdio.h>
#include <stdlib.h>

/* Lets restricted processes read one of the engine's own files: an install under the user's profile
 * grants them nothing. These are public program files. Where we may not change the list, as under
 * Program Files, ordinary users can read them already. */
static void let_read(wchar_t *path, PSID restricted)
{
    PACL old = 0, made = 0;
    PSECURITY_DESCRIPTOR sd = 0;
    if (GetNamedSecurityInfoW(path, SE_FILE_OBJECT, DACL_SECURITY_INFORMATION, 0, 0, &old, 0, &sd) != ERROR_SUCCESS)
        return;
    int there = 0;
    for (DWORD i = 0; old && i < old->AceCount && !there; i++) {
        ACCESS_ALLOWED_ACE *ace;
        there = GetAce(old, i, (void **)&ace) && ace->Header.AceType == ACCESS_ALLOWED_ACE_TYPE
            && EqualSid((PSID)&ace->SidStart, restricted);
    }
    EXPLICIT_ACCESSW grant = { 0 };
    grant.grfAccessPermissions = GENERIC_READ | GENERIC_EXECUTE;
    grant.grfAccessMode = GRANT_ACCESS;
    grant.grfInheritance = SUB_CONTAINERS_AND_OBJECTS_INHERIT;
    grant.Trustee.TrusteeForm = TRUSTEE_IS_SID;
    grant.Trustee.ptstrName = (LPWSTR)restricted;
    if (!there && SetEntriesInAclW(1, &grant, old, &made) == ERROR_SUCCESS)
        SetNamedSecurityInfoW(path, SE_FILE_OBJECT, DACL_SECURITY_INFORMATION, 0, 0, made, 0);
    LocalFree(made);
    LocalFree(sd);
}

/* The program, the C runtime beside it and its time zones: all a page process reads of ours. */
static void let_read_engine(PSID restricted)
{
    wchar_t path[MAX_PATH * 2 + 32];
    DWORD length = GetModuleFileNameW(0, path, MAX_PATH * 2);
    if (!length || length >= MAX_PATH * 2)
        return;
    let_read(path, restricted);
    wchar_t *name = wcsrchr(path, L'\\');
    if (!name)
        return;
    wcscpy(name + 1, L"vcruntime140.dll");
    let_read(path, restricted);
    wcscpy(name + 1, L"zoneinfo");
    let_read(path, restricted);
}

static HANDLE page_token(void)
{
    static HANDLE cached;
    if (cached)
        return cached;
    HANDLE own, made;
    if (!OpenProcessToken(GetCurrentProcess(), TOKEN_ALL_ACCESS, &own))
        return 0;
    static BYTE groups[16384], user[256];
    DWORD used;
    PSID everyone = 0, users = 0, restricted = 0, low = 0, logon = 0;
    wchar_t *me = 0, text[512];
    PSECURITY_DESCRIPTOR sd = 0;
    int ok = GetTokenInformation(own, TokenGroups, groups, sizeof groups, &used)
        && GetTokenInformation(own, TokenUser, user, sizeof user, &used)
        && ConvertStringSidToSidW(L"S-1-1-0", &everyone) && ConvertStringSidToSidW(L"S-1-5-32-545", &users)
        && ConvertStringSidToSidW(L"S-1-5-12", &restricted) && ConvertStringSidToSidW(L"S-1-16-4096", &low)
        && ConvertSidToStringSidW(((TOKEN_USER *)user)->User.Sid, &me);
    TOKEN_GROUPS *g = (TOKEN_GROUPS *)groups;
    for (DWORD i = 0; ok && i < g->GroupCount; i++)
        if ((g->Groups[i].Attributes & SE_GROUP_LOGON_ID) == SE_GROUP_LOGON_ID)
            logon = g->Groups[i].Sid;
    SID_AND_ATTRIBUTES only[4] = { { everyone, 0 }, { users, 0 }, { restricted, 0 }, { logon, 0 } };
    ok = ok && CreateRestrictedToken(own, DISABLE_MAX_PRIVILEGE, 0, 0, 0, 0, logon ? 4 : 3, only, &made);
    CloseHandle(own);
    if (!ok)
        return 0;
    /* What a page process creates it must be able to open again. */
    TOKEN_DEFAULT_DACL dacl;
    BOOL present, defaulted;
    swprintf(text, 512, L"D:(A;;GA;;;%ls)(A;;GA;;;SY)(A;;GA;;;RC)", me);
    TOKEN_MANDATORY_LABEL label = { { low, SE_GROUP_INTEGRITY } };
    ok = ConvertStringSecurityDescriptorToSecurityDescriptorW(text, SDDL_REVISION_1, &sd, 0)
        && GetSecurityDescriptorDacl(sd, &present, &dacl.DefaultDacl, &defaulted)
        && SetTokenInformation(made, TokenDefaultDacl, &dacl, sizeof dacl)
        && SetTokenInformation(made, TokenIntegrityLevel, &label, sizeof label + GetLengthSid(low));
    if (!ok) {
        CloseHandle(made);
        return 0;
    }
    let_read_engine(restricted);
    cached = made;
    return cached;
}

static wchar_t *widen(const unsigned char *text, size_t size, size_t *length)
{
    int need = size ? MultiByteToWideChar(CP_UTF8, 0, (const char *)text, (int)size, 0, 0) : 0;
    wchar_t *wide = calloc((size_t)need + 2, sizeof(wchar_t));
    if (wide && need)
        MultiByteToWideChar(CP_UTF8, 0, (const char *)text, (int)size, wide, need);
    *length = (size_t)need;
    return wide;
}

/* Start this program again as a page process. `args` follows the program's name; `env` is one
 * variable to a line. Returns the process id, or -1: there is no unsandboxed second try. */
int slide_spawn(const unsigned char *args, size_t args_size, const unsigned char *env, size_t env_size)
{
    HANDLE token = page_token();
    wchar_t self[MAX_PATH * 2];
    DWORD self_length = GetModuleFileNameW(0, self, MAX_PATH * 2);
    if (!token || !self_length || self_length >= MAX_PATH * 2)
        return -1;
    size_t tail_length, block_length;
    wchar_t *tail = widen(args, args_size, &tail_length);
    wchar_t *block = widen(env, env_size, &block_length);
    wchar_t *line = calloc(tail_length + self_length + 8, sizeof(wchar_t));
    int pid = -1;
    SECURITY_ATTRIBUTES inherit = { sizeof inherit, 0, TRUE };
    HANDLE nul = CreateFileW(L"NUL", GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, &inherit,
                             OPEN_EXISTING, 0, 0);
    LPPROC_THREAD_ATTRIBUTE_LIST list = 0;
    if (tail && block && line && nul != INVALID_HANDLE_VALUE) {
        swprintf(line, tail_length + self_length + 8, L"\"%ls\"%ls", self, tail);
        for (size_t i = 0; i < block_length; i++)
            if (block[i] == L'\n')
                block[i] = 0;
        DWORD64 policy = PROCESS_CREATION_MITIGATION_POLICY_DEP_ENABLE
            | PROCESS_CREATION_MITIGATION_POLICY_SEHOP_ENABLE
            | PROCESS_CREATION_MITIGATION_POLICY_HEAP_TERMINATE_ALWAYS_ON
            | PROCESS_CREATION_MITIGATION_POLICY_BOTTOM_UP_ASLR_ALWAYS_ON
            | PROCESS_CREATION_MITIGATION_POLICY_HIGH_ENTROPY_ASLR_ALWAYS_ON
            | PROCESS_CREATION_MITIGATION_POLICY_STRICT_HANDLE_CHECKS_ALWAYS_ON
            | PROCESS_CREATION_MITIGATION_POLICY_PROHIBIT_DYNAMIC_CODE_ALWAYS_ON
            | PROCESS_CREATION_MITIGATION_POLICY_EXTENSION_POINT_DISABLE_ALWAYS_ON
            | PROCESS_CREATION_MITIGATION_POLICY_IMAGE_LOAD_NO_REMOTE_ALWAYS_ON
            | PROCESS_CREATION_MITIGATION_POLICY_IMAGE_LOAD_NO_LOW_LABEL_ALWAYS_ON;
        DWORD no_children = PROCESS_CREATION_CHILD_PROCESS_RESTRICTED;
        SIZE_T size = 0;
        InitializeProcThreadAttributeList(0, 3, 0, &size);
        list = malloc(size);
        STARTUPINFOEXW start = { 0 };
        PROCESS_INFORMATION made;
        /* Ours may be a folder the new process cannot open. */
        wchar_t home[MAX_PATH] = L"";
        GetSystemDirectoryW(home, MAX_PATH);
        if (list && InitializeProcThreadAttributeList(list, 3, 0, &size)
            && UpdateProcThreadAttribute(list, 0, PROC_THREAD_ATTRIBUTE_MITIGATION_POLICY, &policy, sizeof policy, 0, 0)
            && UpdateProcThreadAttribute(list, 0, PROC_THREAD_ATTRIBUTE_CHILD_PROCESS_POLICY, &no_children,
                                         sizeof no_children, 0, 0)
            && UpdateProcThreadAttribute(list, 0, PROC_THREAD_ATTRIBUTE_HANDLE_LIST, &nul, sizeof nul, 0, 0)) {
            start.StartupInfo.cb = sizeof start;
            start.StartupInfo.dwFlags = STARTF_USESTDHANDLES;
            start.StartupInfo.hStdInput = start.StartupInfo.hStdOutput = start.StartupInfo.hStdError = nul;
            start.lpAttributeList = list;
            if (CreateProcessAsUserW(token, self, line, 0, 0, TRUE,
                                     EXTENDED_STARTUPINFO_PRESENT | CREATE_UNICODE_ENVIRONMENT
                                         | CREATE_NEW_PROCESS_GROUP | DETACHED_PROCESS,
                                     block, home, &start.StartupInfo, &made)) {
                pid = (int)made.dwProcessId;
                CloseHandle(made.hThread);
                CloseHandle(made.hProcess);
            }
            DeleteProcThreadAttributeList(list);
        }
    }
    if (nul != INVALID_HANDLE_VALUE)
        CloseHandle(nul);
    free(list);
    free(line);
    free(block);
    free(tail);
    return pid;
}
