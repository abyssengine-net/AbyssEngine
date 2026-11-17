// POSIX semaphores for Jolt under WASI's C library without threads, which declares them
// (semaphore.h, as C names, extern "C", which these definitions keep) but defines none: Jolt's job
// system names them (Jolt/Core/Semaphore.cpp) for its threads, of which a game in a browser starts
// none. On the one thread there is, a wait finds what was posted or nothing to wait for, since no
// other thread could ever post; so it takes one if there is one, and returns either way.

#include <semaphore.h>

int sem_init(sem_t *semaphore, int shared, unsigned value)
{
    (void)shared;
    *(volatile int *)semaphore = (int)value;
    return 0;
}

int sem_destroy(sem_t *semaphore)
{
    (void)semaphore;
    return 0;
}

int sem_post(sem_t *semaphore)
{
    *(volatile int *)semaphore += 1;
    return 0;
}

int sem_wait(sem_t *semaphore)
{
    if (*(volatile int *)semaphore > 0)
    {
        *(volatile int *)semaphore -= 1;
    }
    return 0;
}
