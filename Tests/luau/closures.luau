local function counter()
    local c = 0
    return function()
        c = c + 1
        return c
    end
end

local c1, c2 = counter(), counter()
print(c1(), c1(), c1(), c2())

local function multi()
    return 1, 2, 3
end

print(multi())
local x, y = multi()
print(x, y)

local function va(...)
    return select("#", ...), ...
end

print(va(7, nil, 9))

local obj = {v = 42}
function obj:get()
    return self.v
end
print(obj:get())
