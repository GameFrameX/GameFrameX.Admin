import { defineStore } from 'pinia'
import { ref } from 'vue'
import { gameAreaPagePost } from '../api/gameArea'
import { GameServerStatus } from '../api/gameArea/types'

export interface ServerOption {
    id: string
    name: string
    serverStatus: GameServerStatus
}

export const useServerStore = defineStore('server', () => {
    const servers = ref<ServerOption[]>([])
    const selectedServerId = ref('')
    const loading = ref(false)
    const loaded = ref(false)
    const loadFailed = ref(false)
    let pending: Promise<ServerOption[]> | undefined
    let generation = 0

    function selectServer(serverId: string): void {
        selectedServerId.value = servers.value.some(server => server.id === serverId) ? serverId : ''
    }

    function loadServers(force = false): Promise<ServerOption[]> {
        if (pending) return pending
        if (loaded.value && !force) return Promise.resolve(servers.value)
        const requestGeneration = generation
        loading.value = true
        loadFailed.value = false
        pending = (async () => {
            try {
                const options = new Map<string, ServerOption>()
                let page = 1
                while (true) {
                    const response = await gameAreaPagePost({ page, pageSize: 100, orderBy: 'Id' })
                    if (requestGeneration !== generation) return []
                    const result = response.data.data
                    for (const server of result.items ?? []) {
                        const identifier = server.id == null ? '' : String(server.id)
                        if (identifier && server.serverStatus !== GameServerStatus.Merged) options.set(identifier, { id: identifier, name: server.name || identifier, serverStatus: server.serverStatus ?? GameServerStatus.Unknown })
                    }
                    if (!(result.hasNextPage || page < (result.totalPages ?? 0))) break
                    page += 1
                }
                servers.value = [...options.values()]
                loaded.value = true
                selectServer(selectedServerId.value)
                return servers.value
            } catch (error) {
                if (requestGeneration !== generation) return []
                servers.value = []
                loaded.value = false
                loadFailed.value = true
                selectedServerId.value = ''
                throw error
            } finally {
                if (requestGeneration === generation) {
                    loading.value = false
                    pending = undefined
                }
            }
        })()
        return pending
    }

    function retirePendingRead(): void {
        generation += 1
        pending = undefined
        loading.value = false
    }

    function resetServers(): void {
        retirePendingRead()
        servers.value = []
        loaded.value = false
        loadFailed.value = false
        selectedServerId.value = ''
    }

    return { servers, selectedServerId, loading, loaded, loadFailed, loadServers, selectServer, retirePendingRead, resetServers }
})
