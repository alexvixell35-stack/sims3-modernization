# Queue drafts awaiting a build

`*.json.draft` files are not queues: the gate and queue.ts do not pick them up. Each file's `note` lists what is missing before it moves to the parent folder.
