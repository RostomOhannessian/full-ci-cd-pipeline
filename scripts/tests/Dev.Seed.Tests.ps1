#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }
# requirements: REQ-DATA-007

BeforeAll {
    Import-Module (Join-Path $PSScriptRoot '..' 'modules' 'Dev.Seed.psm1') -Force
    Import-Module (Join-Path $PSScriptRoot '..' 'modules' 'Dev.Api.psm1') -Force
    $script:SeedFile = Join-Path $PSScriptRoot '..' 'seed' 'demo-catalog.json'
}

Describe 'Test-DevLoopbackUrl' {
    It 'accepts an address that names this machine' -ForEach @('http://127.0.0.1:8080', 'http://localhost:8080', 'https://localhost', 'http://[::1]:8080') {
        Test-DevLoopbackUrl -Url $_ | Should -BeTrue
    }

    It 'refuses every other address, so a seed never reaches a shared environment' -ForEach @('http://catalog.example.com', 'http://10.0.0.5:8080', 'http://127.0.0.1.example.com', 'ftp://localhost', 'localhost:8080', '', 'not a url') {
        Test-DevLoopbackUrl -Url $_ | Should -BeFalse
    }
}

Describe 'Get-DevSeedKey' {
    It 'quotes a key that names the item, because the contract writes the Idempotency-Key as a quoted string' {
        Get-DevSeedKey -Kind category -Text 'Desk accessories' | Should -Be '"seed-category-desk-accessories"'
        Get-DevSeedKey -Kind product -Text 'DEMO-KB-001' | Should -Be '"seed-product-demo-kb-001"'
    }

    It 'gives the same key for the same item, so a second run replays the first' {
        Get-DevSeedKey -Kind product -Text 'DEMO-MN-002' | Should -Be (Get-DevSeedKey -Kind product -Text 'DEMO-MN-002')
    }
}

Describe 'Read-DevSeedFile' {
    It 'reads the demonstration catalog, and every product names a category of the file' {
        $seed = Read-DevSeedFile -Path $script:SeedFile

        @($seed.categories).Count | Should -BeGreaterThan 0
        @($seed.products).Count | Should -BeGreaterThan @($seed.categories).Count
        @($seed.products | ForEach-Object { $_.sku } | Sort-Object -Unique).Count | Should -Be @($seed.products).Count
    }

    It 'fails for a product whose category is not in the file' {
        $path = Join-Path $TestDrive 'bad.json'
        '{"categories":[{"name":"A"}],"products":[{"sku":"X-1","name":"n","description":null,"price":{"amount":"1","currency":"USD"},"category":"B"}]}' | Set-Content -Path $path

        { Read-DevSeedFile -Path $path } | Should -Throw "*names the category 'B'*"
    }
}

Describe 'Invoke-DevSeed' {
    BeforeEach {
        Mock -ModuleName Dev.Seed Write-DevMessage { }
        $script:Calls = [System.Collections.Generic.List[object]]::new()
    }

    It 'refuses an API address that is not this machine and sends nothing' {
        Mock -ModuleName Dev.Seed Invoke-DevApi { throw 'no request may be sent' }

        Invoke-DevSeed -ApiUrl 'https://catalog.example.com' -Token 't' | Should -Be 1

        Should -Invoke -ModuleName Dev.Seed Invoke-DevApi -Times 0 -Exactly
    }

    It 'creates every category and product through the command path with a key that the item names' {
        Mock -ModuleName Dev.Seed Invoke-DevApi {
            [pscustomobject]@{ Status = 201; Headers = @{}; Body = ''; Json = [pscustomobject]@{ id = [guid]::NewGuid().ToString() } }
        }
        $seed = Read-DevSeedFile -Path $script:SeedFile

        Invoke-DevSeed -ApiUrl 'http://127.0.0.1:8080' -Token 't' -SeedPath $script:SeedFile | Should -Be 0

        Should -Invoke -ModuleName Dev.Seed Invoke-DevApi -Times @($seed.categories).Count -Exactly -ParameterFilter { $Method -eq 'Post' -and $Path -eq '/api/v1/categories' -and $Header['Idempotency-Key'] -like '"seed-category-*"' }
        Should -Invoke -ModuleName Dev.Seed Invoke-DevApi -Times @($seed.products).Count -Exactly -ParameterFilter { $Method -eq 'Post' -and $Path -eq '/api/v1/products' -and $Header['Idempotency-Key'] -like '"seed-product-*"' }
        Should -Invoke -ModuleName Dev.Seed Invoke-DevApi -Times 0 -Exactly -ParameterFilter { $Method -ne 'Post' }
    }

    It 'treats a category and a product that already exist as present and finds the category by its name' {
        Mock -ModuleName Dev.Seed Invoke-DevApi {
            if ($Method -eq 'Get') {
                return [pscustomobject]@{ Status = 200; Headers = @{}; Body = ''; Json = [pscustomobject]@{ items = @(
                            [pscustomobject]@{ id = 'c1'; name = 'Keyboards' }, [pscustomobject]@{ id = 'c2'; name = 'Monitors' }, [pscustomobject]@{ id = 'c3'; name = 'Desk accessories' }) } }
            }
            [pscustomobject]@{ Status = 409; Headers = @{}; Body = ''; Json = $null }
        }

        Invoke-DevSeed -ApiUrl 'http://localhost:8080' -Token 't' -SeedPath $script:SeedFile | Should -Be 0

        Should -Invoke -ModuleName Dev.Seed Invoke-DevApi -ParameterFilter { $Method -eq 'Post' -and $Path -eq '/api/v1/products' -and $Body -like '*"categoryId":"c1"*' }
    }

    It 'returns 1 when the API refuses an item' {
        Mock -ModuleName Dev.Seed Invoke-DevApi { [pscustomobject]@{ Status = 401; Headers = @{}; Body = ''; Json = $null } }

        Invoke-DevSeed -ApiUrl 'http://127.0.0.1:8080' -Token 'bad' -SeedPath $script:SeedFile | Should -Be 1
    }
}
