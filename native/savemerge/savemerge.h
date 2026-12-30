// Offline save merge core (docs/1005 section 8). Nothing in the game calls this.
#pragma once
enum { SM_OK = 0, SM_REFUSED = 1, SM_FAILED = 2 };
// Reads the job file, writes <work>.merge and nothing else but <work>.merge.offs, a spill of the save's record offset table that the
// system deletes when the writer closes it or dies; the working copy is only ever opened for reading.
// On any code but SM_OK the .merge file this run created is deleted.
int SaveMergeRun(const wchar_t* job, volatile long* cancel);
const char* SaveMergeVerify(const wchar_t* job);  // verify.cpp; null = the merged file is good. SaveMergeRun calls it
const char* SaveMergeWhy();  // reason of the last run
unsigned SaveMergePeak();    // most bytes the last run's arena held
#ifdef SAVEMERGE_TEST
extern bool g_smNoLots;           // a job may name no lot: the writer then copies the save
extern bool g_smMapChecksOff;     // the writer skips its map checks, so the verifier's own ones are tested on a written file
extern long long g_smWriteBudget;  // bytes the writer may still write before a write fails as "disk full"; -1 = no limit
extern long long g_smKillAt;       // the process ends itself once the writer wrote this many bytes; -1 = never
#endif
